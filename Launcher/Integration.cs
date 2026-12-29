using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Management;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace StrafeAnalyzer.Launcher;

internal enum Stage { Missing, Detected, Incompatible, Loaded, Initializing, Ready, Error, Disabled, Replay }

internal static class Game {
    const string Fingerprint="393d199fb60da6b2333b7f610b175b5b682cfd0e3ed3cd672bb17fbea66d5613";
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CommandLineToArgvW(string line,out int argc);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    internal static void ReturnFocus(Process process,IntPtr editor) {
        if(process==null || process.HasExited || GetForegroundWindow()!=editor) return;
        var h=process.MainWindowHandle;
        if(h!=IntPtr.Zero && !IsIconic(h)) SetForegroundWindow(h);
    }
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rectangle rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point point);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    internal static bool Pressed(int key) => (GetAsyncKeyState(key)&0x8000)!=0;
    internal static bool Visible(Process process,out Rectangle area,IntPtr editor=default) {
        area=Rectangle.Empty;
        if(process==null || process.HasExited) return false;
        IntPtr h=process.MainWindowHandle;
        var origin=new Point();
        var foreground=GetForegroundWindow();
        bool editing=editor!=IntPtr.Zero && (foreground==editor || GetAncestor(foreground,3)==editor);
        if(h==IntPtr.Zero || IsIconic(h) || (h!=foreground && !editing) || !GetClientRect(h,out area) || !ClientToScreen(h,ref origin)) return false;
        area.Location=origin;
        return area.Width>=640 && area.Height>=480;
    }
    internal static bool Insecure(string line) {
        if(string.IsNullOrWhiteSpace(line)) return false;
        var p=CommandLineToArgvW(line,out int n);
        if(p==IntPtr.Zero) return false;
        bool ok=false;
        try {
            for(int i=1;i<n;i++) {
                string arg=Marshal.PtrToStringUni(Marshal.ReadIntPtr(p,i*IntPtr.Size));
                if(arg.Equals("-secure",StringComparison.OrdinalIgnoreCase)) return false;
                if(arg.Equals("-insecure",StringComparison.OrdinalIgnoreCase)) ok=true;
            }
        } finally { LocalFree(p); }
        return ok;
    }
    internal static bool Compatible(string root) {
        var path=Path.Combine(root,"cstrike","bin","x64","client.dll");
        if(!File.Exists(path)) return false;
        using var sha=SHA256.Create();
        using var f=File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").Equals(Fingerprint,StringComparison.OrdinalIgnoreCase);
    }
    internal static Process Find() {
        var matches=Process.GetProcessesByName("cstrike_win64");
        if(matches.Length==1) return matches[0];
        foreach(var p in matches) p.Dispose();
        if(matches.Length>1) throw new InvalidOperationException("Keep only one CS:S instance open.");
        return null;
    }
    internal static string Verify(Process p) {
        using var query=new ManagementObjectSearcher("SELECT CommandLine, ExecutablePath FROM Win32_Process WHERE ProcessId="+p.Id);
        using var rows=query.Get();
        foreach(ManagementObject row in rows) {
            using(row) {
                if(!Insecure(row["CommandLine"] as string)) throw new InvalidOperationException("Start CS:S with -insecure and without -secure.");
                string file=row["ExecutablePath"] as string;
                if(file!=null && !p.HasExited && Path.GetFileName(file).Equals("cstrike_win64.exe",StringComparison.OrdinalIgnoreCase))
                    return Path.GetDirectoryName(file);
            }
        }
        throw new InvalidOperationException("Could not verify the game launch options.");
    }
}

// Only inspect running local SRCDS instances. No probes or connections.
internal sealed class LocalServer {
    public const int Magic=0x324C4153;
    // Both dedicated servers run the same SourcePawn plugin and use the same
    // fixed-width file format. This list is separate from the x64 game gate.
    static readonly string[] ServerProcesses={"srcds_win64","srcds"};
    internal static bool IsServerImage(string file) =>
        ServerProcesses.Any(name=>string.Equals(Path.GetFileName(file),name+".exe",StringComparison.OrdinalIgnoreCase));
    public string Root {get;}
    public int Address {get;}
    public int Port {get;}
    public long Started {get;}
    public string Endpoint {get;}
    internal LocalServer(string root,long started,int address,int port) {
        Root=root; Started=started; Address=address; Port=port;
        Endpoint=new IPEndPoint(ToIP(address),port).ToString();
    }
    static IPAddress ToIP(int n) => new IPAddress(new[]{(byte)(n>>24),(byte)(n>>16),(byte)(n>>8),(byte)n});
    public bool SameAs(LocalServer other) => other!=null && Root.Equals(other.Root,StringComparison.OrdinalIgnoreCase)
        && Started==other.Started && Address==other.Address && Port==other.Port;

    static IEnumerable<IPAddress> Addresses() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up)
        .SelectMany(n=>n.GetIPProperties().UnicastAddresses)
        .Select(a=>a.Address).Where(ip=>ip.AddressFamily==AddressFamily.InterNetwork);

    internal static LocalServer Read(string root,DateTime started,IEnumerable<IPAddress> local) {
        string sm=Path.Combine(root,"cstrike","addons","sourcemod");
        string path=Path.Combine(sm,"data","strafe_local.endpoint");
        if(!File.Exists(Path.Combine(sm,"plugins","strafe_local.smx")) ||
            !File.Exists(path) || File.GetLastWriteTimeUtc(path)<started) return null;
        using var r=new BinaryReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete));
        if(r.BaseStream.Length!=12 || r.ReadInt32()!=Magic) return null;
        int address=r.ReadInt32(), port=r.ReadInt32();
        if(address==0 || port<1 || port>65535) return null;
        var ip=ToIP(address);
        if(!IPAddress.IsLoopback(ip) && !local.Contains(ip)) return null;
        return new LocalServer(root,started.Ticks,address,port);
    }
    internal static LocalServer Select(List<LocalServer> servers,string preferred) {
        if(servers.Count==1) return servers[0];
        var matching=servers.Where(s=>s.Root.Equals(preferred,StringComparison.OrdinalIgnoreCase)).ToList();
        return matching.Count==1 ? matching[0] : null;
    }
    internal static LocalServer Find(string preferred,out bool ambiguous) => Find(preferred,out ambiguous,out _);
    internal static LocalServer Find(string preferred,out bool ambiguous,out bool running) {
        var servers=new List<LocalServer>();
        running=false;
        foreach(var p in ServerProcesses.SelectMany(name=>Process.GetProcessesByName(name))) {
            using(p) try {
                string path=p.MainModule?.FileName;
                if(!IsServerImage(path) || p.HasExited) continue;
                running=true;
                var server=Read(Path.GetDirectoryName(path),p.StartTime.ToUniversalTime(),Addresses());
                if(server!=null && !p.HasExited) servers.Add(server);
            } catch(Exception ex) when(ex is IOException or InvalidOperationException or UnauthorizedAccessException
                or System.ComponentModel.Win32Exception) { /* Session ended or files are being replaced. */ }
        }
        var result=Select(servers,preferred);
        ambiguous=servers.Count>1 && result==null;
        return result;
    }
}

internal sealed class Session : IDisposable {
    public LocalServer Server {get;}
    readonly string request, data;
    readonly int lease;
    readonly Feed feed;
    readonly Stopwatch clock=Stopwatch.StartNew();
    long nextWrite, lastFrame=-1;
    public string Map=>feed.Map;
    public bool Fresh=>lastFrame>=0 && clock.ElapsedMilliseconds-lastFrame<800;
    public bool Timeout=>clock.ElapsedMilliseconds-(lastFrame<0 ? 0 : lastFrame)>8000;

    public Session(LocalServer server) {
        Server=server;
        string root=server.Root;
        if(string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root) || root.StartsWith(@"\\") ||
            new DriveInfo(Path.GetPathRoot(root)).DriveType!=DriveType.Fixed) throw new IOException("Choose a local server drive.");
        string sm=Path.Combine(root,"cstrike","addons","sourcemod");
        if(!File.Exists(Path.Combine(sm,"plugins","strafe_local.smx")) || !Directory.Exists(Path.Combine(sm,"data")))
            throw new FileNotFoundException("Install strafe_local.smx in cstrike\\addons\\sourcemod\\plugins on your server.");
        request=Path.Combine(sm,"data","strafe_local.request");
        data=Path.Combine(sm,"data","strafe_local.bin");
        lease=new Random(Guid.NewGuid().GetHashCode()).Next(1,int.MaxValue);
        feed=new Feed(lease);
    }
    public List<Tick> Read(out bool reset) {
        reset=false;
        if(clock.ElapsedMilliseconds>=nextWrite) {
            using(var w=new BinaryWriter(new FileStream(request,FileMode.Create,FileAccess.Write,FileShare.ReadWrite))) {
                w.Write(lease); w.Write((int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                w.Write(LocalServer.Magic); w.Write(Server.Address); w.Write(Server.Port);
            }
            nextWrite=clock.ElapsedMilliseconds+900;
        }
        if(!File.Exists(data)) return null;
        using var file=new FileStream(data,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        var ticks=feed.Poll(file,out reset);
        if(ticks.Count>0) lastFrame=clock.ElapsedMilliseconds;
        return ticks;
    }
    public void Dispose() {
        try {
            if(File.Exists(request)) {
                using(var r=new BinaryReader(File.OpenRead(request))) if(r.ReadInt32()!=lease) return;
                File.Delete(request);
            }
        } catch(Exception ex) { Local.Log(ex.Message); } // Server also expires the lease.
    }
}

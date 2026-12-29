using System;
using System.IO;
using System.Text;
using System.Collections.Generic;

namespace StrafeAnalyzer;

// Keep file layout explicit. No native structs or address-sized fields.
public static class Wire {
    public const int Magic=0x314C4153, Slots=2048, SlotSize=96, Header=80;
    public static Tick Read(BinaryReader r) {
        var t=new Tick { Number=r.ReadInt32(),Command=r.ReadInt32(),Time=r.ReadSingle(),Interval=r.ReadSingle(),Keys=(Buttons)r.ReadInt32() };
        int flags=r.ReadInt32();
        t.Ground=(flags&1)!=0; t.Crouched=(flags&2)!=0;
        t.X=r.ReadSingle(); t.Y=r.ReadSingle(); t.Z=r.ReadSingle();
        t.Vx=r.ReadSingle(); t.Vy=r.ReadSingle(); t.Vz=r.ReadSingle();
        t.Pitch=r.ReadSingle(); t.Yaw=r.ReadSingle(); t.Roll=r.ReadSingle();
        t.AirAccel=r.ReadSingle(); t.Gravity=r.ReadSingle();
        t.ForwardMove=r.ReadSingle(); t.SideMove=r.ReadSingle(); t.FpsMax=r.ReadInt32();
        if(!t.Valid || (flags&~3)!=0) throw new InvalidDataException("Invalid tick");
        return t;
    }
    public static void Write(BinaryWriter w, Tick t) {
        if(!t.Valid) throw new InvalidDataException("Invalid tick");
        w.Write(t.Number); w.Write(t.Command); w.Write(t.Time); w.Write(t.Interval); w.Write((int)t.Keys);
        w.Write((t.Ground?1:0)|(t.Crouched?2:0));
        w.Write(t.X); w.Write(t.Y); w.Write(t.Z); w.Write(t.Vx); w.Write(t.Vy); w.Write(t.Vz);
        w.Write(t.Pitch); w.Write(t.Yaw); w.Write(t.Roll); w.Write(t.AirAccel); w.Write(t.Gravity);
        w.Write(t.ForwardMove); w.Write(t.SideMove); w.Write(t.FpsMax);
    }
}

public sealed class Feed {
    readonly int lease;
    int generation, position;
    public string Map {get; private set;}
    public Feed(int id) { lease=id>0 ? id : throw new ArgumentOutOfRangeException(); }
    public List<Tick> Poll(Stream input,out bool reset) {
        reset=false;
        var batch=new List<Tick>();
        if(input.Length<Wire.Header) return batch;
        using var r=new BinaryReader(input,Encoding.UTF8,true);
        input.Position=0;
        if(r.ReadInt32()!=Wire.Magic || r.ReadInt32()!=lease) return batch;
        int epoch=r.ReadInt32(), last=r.ReadInt32();
        if(epoch<=0 || last<1 || last==int.MaxValue) return batch;
        string map=Encoding.UTF8.GetString(r.ReadBytes(64)).Split('\0')[0];
        if(string.IsNullOrWhiteSpace(map)) throw new InvalidDataException("Missing map");
        bool changed=epoch!=generation || map!=Map || last<position || last-position>Wire.Slots;
        int first=changed ? Math.Max(1,last-Wire.Slots+1) : position+1;
        for(int seq=first;seq<=last;seq++) {
            input.Position=Wire.Header+(seq-1)%Wire.Slots*Wire.SlotSize;
            if(input.Length-input.Position<Wire.SlotSize || r.ReadInt32()!=seq || r.ReadInt32()!=epoch) return new List<Tick>();
            var t=Wire.Read(r);
            if(r.ReadInt32()!=lease || r.ReadInt32()!=seq) return new List<Tick>();
            batch.Add(t);
        }
        input.Position=0;
        if(r.ReadInt32()!=Wire.Magic || r.ReadInt32()!=lease || r.ReadInt32()!=epoch) return new List<Tick>();
        reset=changed; generation=epoch; position=last; Map=map;
        return batch;
    }
}

public sealed class Recording : IDisposable {
    readonly BinaryWriter writer;
    const int Format=0x31524153;
    public Recording(string file,string map) {
        if(string.IsNullOrWhiteSpace(map) || Encoding.UTF8.GetByteCount(map)>255) throw new ArgumentException("Map");
        writer=new BinaryWriter(new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
        try { writer.Write(Format); writer.Write(map); }
        catch { writer.Dispose(); throw; }
    }
    public void Add(Tick t) { Wire.Write(writer,t); if(t.Command%64==0) writer.Flush(); }
    public void Dispose() => writer.Dispose();
    public static IEnumerable<Tick> Load(string path,Action<string> onMap) {
        using var r=new BinaryReader(File.OpenRead(path));
        if(r.ReadInt32()!=Format) throw new InvalidDataException("Unknown run format");
        int n=r.ReadByte();
        if((n&128)!=0) n=(n&127)|(r.ReadByte()<<7);
        if(n==0 || n>255) throw new InvalidDataException("Invalid map");
        onMap(Encoding.UTF8.GetString(r.ReadBytes(n)));
        long remaining=r.BaseStream.Length-r.BaseStream.Position;
        if(remaining==0 || remaining%80!=0) throw new InvalidDataException("Incomplete run");
        while(r.BaseStream.Position<r.BaseStream.Length) yield return Wire.Read(r);
    }
}

// Shavit v12 stores positions and commands, not measured velocity or server convars.
// Velocity is a finite difference. The caller supplies physics for offline estimates.
public static class Shavit {
    public static IEnumerable<Tick> Load(string path,Action<string> onMap,float airAccel,float gravity) {
        using var r=new BinaryReader(File.OpenRead(path));
        foreach(char c in "12:{SHAVITREPLAYFORMAT}{FINAL}\n")
            if(r.ReadByte()!=c) throw new InvalidDataException("Expected shavit v12");
        var name=new List<byte>();
        for(int b;(b=r.ReadByte())!=0;) {
            if(name.Count>=255) throw new InvalidDataException("Invalid map");
            name.Add((byte)b);
        }
        onMap(Encoding.UTF8.GetString(name.ToArray()));
        r.ReadUInt16();
        long frames=(long)r.ReadInt32()+r.ReadInt32();
        r.ReadSingle(); r.ReadInt32();
        frames+=r.ReadInt32();
        float rate=r.ReadSingle();
        r.ReadSingle(); r.ReadSingle(); r.ReadInt32();
        if(!(rate>=10 && rate<=1000) || frames<2 || r.BaseStream.Length-r.BaseStream.Position!=frames*40)
            throw new InvalidDataException("Invalid replay size or rate");
        Tick prev=null;
        for(int i=1;i<=frames;i++) {
            var t=new Tick {Number=i,Command=i,Time=i/rate,Interval=1/rate,AirAccel=airAccel,Gravity=gravity,
                X=r.ReadSingle(),Y=r.ReadSingle(),Z=r.ReadSingle(),Pitch=r.ReadSingle(),Yaw=r.ReadSingle(),Keys=(Buttons)r.ReadInt32()};
            int flags=r.ReadInt32();
            t.Ground=(flags&1)!=0; t.Crouched=(flags&2)!=0;
            r.ReadInt32(); r.ReadInt32();
            t.ForwardMove=r.ReadInt16(); t.SideMove=r.ReadInt16();
            if(prev!=null) {
                t.Vx=(t.X-prev.X)*rate; t.Vy=(t.Y-prev.Y)*rate; t.Vz=(t.Z-prev.Z)*rate;
                if(!t.Valid) throw new InvalidDataException("Invalid replay tick");
                yield return t;
            }
            prev=t;
        }
    }
}

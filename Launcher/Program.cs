using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace StrafeAnalyzer.Launcher;

internal static class Program {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread]
    static void Main() {
        using var guard=new Mutex(true,@"Local\StrafeAnalyzerLocal.v1",out var first);
        if(!first) { MessageBox.Show("Strafe Analyzer уже запущен."); return; }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try { Application.Run(new MainForm()); }
        catch(Exception ex) { Local.Log(ex.ToString()); MessageBox.Show(ex.Message,"Strafe Analyzer"); }
    }
}

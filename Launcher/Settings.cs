using System;
using System.IO;
using System.Drawing;
using System.ComponentModel;
using System.Xml;
using System.Xml.Serialization;
using static System.Math;

namespace StrafeAnalyzer.Launcher;

internal static class Local {
    public static string Root {get;internal set;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"StrafeAnalyzerLocal");
    public static string Config=>Path.Combine(Root,"display.xml");
    public static string Runs=>Path.Combine(Root,"Runs");
    public static void Log(string message) {
        try {
            Directory.CreateDirectory(Root);
            var file=Path.Combine(Root,"analyzer.log");
            if(File.Exists(file) && new FileInfo(file).Length>2000000) File.Copy(file,file+".old",true);
            if(File.Exists(file) && new FileInfo(file).Length>2000000) File.WriteAllText(file,"");
            File.AppendAllText(file,$"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}\r\n");
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}

public enum GraphStyle { Filled, Line, Horizontal, Vertical }
public enum PathStyle { Line, Dots }
public enum Mode { Bhop, Surf, KZ, HNS }

public sealed class Settings {
    [Browsable(false)] public string Server {get;set;}="";
    [Browsable(false)] public bool Auto {get;set;}
    [Category("1 · HUD")] public bool StrafeTrainer {get;set;}=true;
    [Category("1 · HUD")] public bool SyncTrainer {get;set;}=true;
    [Category("1 · HUD")] public bool VelocityGraph {get;set;}=true;
    [Category("1 · HUD")] public bool ScrollGraph {get;set;}=true;
    [Category("1 · HUD")] public bool ShowKeys {get;set;}=true;
    [Category("1 · HUD")] public bool DirectionGraph {get;set;}=true;
    [Category("1 · HUD")] public bool MovementVectors {get;set;}=true;
    [Category("1 · HUD")] public bool DeadZones {get;set;}=true;
    [Category("1 · HUD")] public bool CoachingStats {get;set;}=true;
    [Category("1 · HUD")] public bool JumpEstimate {get;set;}=true;
    [Category("1 · HUD")] public bool FpsCheck {get;set;}=true;
    [Category("1 · HUD")] public bool Tempo {get;set;}
    [Category("1 · HUD")] public bool ShowAngles {get;set;}
    [Category("2 · Trainer")] public Mode Mode {get;set;}
    [Category("2 · Trainer")] public GraphStyle Style {get;set;}
    [Category("2 · Trainer")] public bool Smooth {get;set;}=true;
    [Category("2 · Trainer"), Description("Подбирать масштаб графиков угла и скорости по видимой истории.")]
    public bool AutoScale {get;set;}=true;
    [Category("2 · Trainer")] public bool Invert {get;set;}
    [Category("2 · Trainer")] public int History {get;set;}=85;
    [Category("2 · Trainer")] public int SwitchHistory {get;set;}=8;
    [Category("2 · Trainer")] public int TargetStrafes {get;set;}=6;
    [Category("2 · Trainer")] public double LossTolerance {get;set;}=0.01;
    [Category("2 · Trainer")] public int DataWidth {get;set;}=5;
    [Category("2 · Trainer")] public int DataHeight {get;set;}=5;
    [Category("2 · Trainer")] public int LineSize {get;set;}=2;
    [Category("3 · Position (%)")] public bool Centered {get;set;}=true;
    [Category("3 · Position (%)")] public int GraphX {get;set;}=50;
    [Category("3 · Position (%)")] public int GraphY {get;set;}=80;
    [Category("3 · Position (%)")] public int SyncX {get;set;}=86;
    [Category("3 · Position (%)")] public int SyncY {get;set;}=23;
    [Category("3 · Position (%)")] public int InfoX {get;set;}=15;
    [Category("3 · Position (%)")] public int InfoY {get;set;}=23;
    [Category("3 · Position (%)")] public int RouteX {get;set;}=86;
    [Category("3 · Position (%)")] public int RouteY {get;set;}=76;
    [Category("4 · Route")] public bool Route {get;set;}=true;
    [Category("4 · Route")] public PathStyle PathStyle {get;set;}
    [Category("4 · Route")] public int DrawDistance {get;set;}=600;
    [Category("4 · Route")] public int PathWidth {get;set;}=2;
    [Category("4 · Route")] public bool RouteLoss {get;set;}=true;
    [Category("4 · Route")] public float ReplayAirAccel {get;set;}=100;
    [Category("4 · Route")] public float ReplayGravity {get;set;}=800;
    [XmlIgnore,Category("5 · Colors")] public Color Synced {get;set;}=Color.FromArgb(86,193,201);
    [XmlIgnore,Category("5 · Colors")] public Color Missed {get;set;}=Color.FromArgb(244,181,54);
    [XmlIgnore,Category("5 · Colors")] public Color Lost {get;set;}=Color.FromArgb(250,91,99);
    [XmlIgnore,Category("5 · Colors")] public Color Ideal {get;set;}=Color.FromArgb(222,232,248);
    [XmlIgnore,Category("5 · Colors")] public Color Counter {get;set;}=Color.MediumPurple;
    [XmlIgnore,Category("5 · Colors")] public Color Left {get;set;}=Color.CornflowerBlue;
    [XmlIgnore,Category("5 · Colors")] public Color Right {get;set;}=Color.Khaki;
    [XmlIgnore,Category("5 · Colors")] public Color PathAir {get;set;}=Color.SkyBlue;
    [XmlIgnore,Category("5 · Colors")] public Color PathGround {get;set;}=Color.Orange;
    [XmlIgnore,Category("5 · Colors")] public Color PathDuck {get;set;}=Color.Orchid;
    [Browsable(false)] public int[] Palette {
        get=>new[]{Synced.ToArgb(),Missed.ToArgb(),Lost.ToArgb(),Ideal.ToArgb(),Counter.ToArgb(),Left.ToArgb(),Right.ToArgb(),PathAir.ToArgb(),PathGround.ToArgb(),PathDuck.ToArgb()};
        set {
            if(value?.Length!=10) return;
            Color C(int i)=>Color.FromArgb(value[i]|unchecked((int)0xff000000));
            Synced=C(0); Missed=C(1); Lost=C(2); Ideal=C(3); Counter=C(4); Left=C(5); Right=C(6);
            PathAir=C(7); PathGround=C(8); PathDuck=C(9);
        }
    }
    public void Clamp() {
        int Limit(int x,int max)=>Max(1,Min(x,max));
        History=Max(4,Limit(History,500)); SwitchHistory=Limit(SwitchHistory,15);
        TargetStrafes=Limit(TargetStrafes,50); DataWidth=Limit(DataWidth,15); DataHeight=Limit(DataHeight,40);
        LineSize=Limit(LineSize,10); PathWidth=Limit(PathWidth,10); DrawDistance=Limit(DrawDistance,10000);
        if(!(LossTolerance>=0 && LossTolerance<=1000)) LossTolerance=0.01;
        if(!(ReplayAirAccel>=0 && ReplayAirAccel<=100000)) ReplayAirAccel=100;
        if(!(ReplayGravity>=0 && ReplayGravity<=100000)) ReplayGravity=800;
        GraphX=Limit(GraphX,100); GraphY=Limit(GraphY,100); SyncX=Limit(SyncX,100); SyncY=Limit(SyncY,100);
        InfoX=Limit(InfoX,100); InfoY=Limit(InfoY,100); RouteX=Limit(RouteX,100); RouteY=Limit(RouteY,100);
    }
    public void Save(string file) {
        Clamp();
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        using(var stream=File.Create(file+".tmp")) new XmlSerializer(typeof(Settings)).Serialize(stream,this);
        if(File.Exists(file)) File.Replace(file+".tmp",file,null);
        else File.Move(file+".tmp",file);
    }
    public static Settings Load(string file) {
        if(!File.Exists(file)) return new Settings();
        using var reader=XmlReader.Create(file,new XmlReaderSettings {DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=65536});
        var result=(Settings)new XmlSerializer(typeof(Settings)).Deserialize(reader);
        result.Clamp();
        return result;
    }
}

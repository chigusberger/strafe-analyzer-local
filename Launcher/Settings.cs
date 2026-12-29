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
    [Category("1 · HUD"),DisplayName("Угол за тик")] public bool StrafeTrainer {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Синхронизация")] public bool SyncTrainer {get;set;}=true;
    [Category("1 · HUD"),DisplayName("График скорости")] public bool VelocityGraph {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Земля и прыжок")] public bool ScrollGraph {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Клавиши")] public bool ShowKeys {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Мышь и клавиши")] public bool DirectionGraph {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Векторы движения")] public bool MovementVectors {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Мёртвые зоны")] public bool DeadZones {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Подсказки")] public bool CoachingStats {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Оценка прыжка")] public bool JumpEstimate {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Низкая частота кадров")] public bool FpsCheck {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Темп смен")] public bool Tempo {get;set;}
    [Category("1 · HUD"),DisplayName("Угол стрейфа")] public bool ShowAngles {get;set;}=true;
    [Category("1 · HUD"),DisplayName("Подробные данные")] public bool Details {get;set;}
    [Category("2 · Trainer"),DisplayName("Режим")] public Mode Mode {get;set;}
    [Category("2 · Trainer"),DisplayName("Вид графика")] public GraphStyle Style {get;set;}
    [Category("2 · Trainer"),DisplayName("Сглаживание")] public bool Smooth {get;set;}=true;
    [Category("2 · Trainer"), DisplayName("Автомасштаб")]
    public bool AutoScale {get;set;}=true;
    [Category("2 · Trainer"),DisplayName("Инверсия")] public bool Invert {get;set;}
    [Category("2 · Trainer"),DisplayName("История тиков")] public int History {get;set;}=85;
    [Category("2 · Trainer"),DisplayName("История смен")] public int SwitchHistory {get;set;}=8;
    [Category("2 · Trainer"),DisplayName("Стрейфов за прыжок")] public int TargetStrafes {get;set;}=6;
    [Category("2 · Trainer"),DisplayName("Порог потери скорости")] public double LossTolerance {get;set;}=0.01;
    [Category("2 · Trainer"),DisplayName("Ширина тика")] public int DataWidth {get;set;}=5;
    [Category("2 · Trainer"),DisplayName("Высота графика")] public int DataHeight {get;set;}=5;
    [Category("2 · Trainer"),DisplayName("Толщина линии")] public int LineSize {get;set;}=2;
    [Category("3 · Положение (%)"),DisplayName("График по центру")] public bool Centered {get;set;}=true;
    [Category("3 · Положение (%)"),DisplayName("График · X")] public double GraphX {get;set;}=50;
    [Category("3 · Положение (%)"),DisplayName("График · Y")] public double GraphY {get;set;}=80;
    [Category("3 · Положение (%)"),DisplayName("Синхронизация · X")] public double SyncX {get;set;}=86;
    [Category("3 · Положение (%)"),DisplayName("Синхронизация · Y")] public double SyncY {get;set;}=23;
    [Category("3 · Положение (%)"),DisplayName("Статистика · X")] public double InfoX {get;set;}=15;
    [Category("3 · Положение (%)"),DisplayName("Статистика · Y")] public double InfoY {get;set;}=23;
    [Category("3 · Положение (%)"),DisplayName("Маршрут · X")] public double RouteX {get;set;}=86;
    [Category("3 · Положение (%)"),DisplayName("Маршрут · Y")] public double RouteY {get;set;}=76;
    [Browsable(false)] public double MenuX {get;set;}=50;
    [Browsable(false)] public double MenuY {get;set;}=4;
    public void ResetLayout() {
        var defaults=new Settings();
        Centered=defaults.Centered;
        GraphX=defaults.GraphX; GraphY=defaults.GraphY; SyncX=defaults.SyncX; SyncY=defaults.SyncY;
        InfoX=defaults.InfoX; InfoY=defaults.InfoY; RouteX=defaults.RouteX; RouteY=defaults.RouteY;
        MenuX=defaults.MenuX; MenuY=defaults.MenuY;
    }
    [Category("4 · Маршрут"),DisplayName("Показать маршрут")] public bool Route {get;set;}=true;
    [Category("4 · Маршрут"),DisplayName("Стиль маршрута")] public PathStyle PathStyle {get;set;}
    [Category("4 · Маршрут"),DisplayName("Дальность")] public int DrawDistance {get;set;}=600;
    [Category("4 · Маршрут"),DisplayName("Толщина маршрута")] public int PathWidth {get;set;}=2;
    [Category("4 · Маршрут"),DisplayName("Потери скорости")] public bool RouteLoss {get;set;}=true;
    [Category("4 · Маршрут"),DisplayName("Повтор · ускорение")] public float ReplayAirAccel {get;set;}=100;
    [Category("4 · Маршрут"),DisplayName("Повтор · гравитация")] public float ReplayGravity {get;set;}=800;
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Синхронно")] public Color Synced {get;set;}=Color.FromArgb(86,193,201);
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Мимо")] public Color Missed {get;set;}=Color.FromArgb(244,181,54);
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Потеря скорости")] public Color Lost {get;set;}=Color.FromArgb(250,91,99);
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Идеальный угол")] public Color Ideal {get;set;}=Color.FromArgb(222,232,248);
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Контрстрейф")] public Color Counter {get;set;}=Color.MediumPurple;
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Влево")] public Color Left {get;set;}=Color.CornflowerBlue;
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Вправо")] public Color Right {get;set;}=Color.Khaki;
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Маршрут · в воздухе")] public Color PathAir {get;set;}=Color.SkyBlue;
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Маршрут · на земле")] public Color PathGround {get;set;}=Color.Orange;
    [XmlIgnore,Category("5 · Цвета"),DisplayName("Маршрут · присед")] public Color PathDuck {get;set;}=Color.Orchid;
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
        double Percent(double n)=>double.IsNaN(n)?50:Max(0,Min(n,100));
        GraphX=Percent(GraphX); GraphY=Percent(GraphY); SyncX=Percent(SyncX); SyncY=Percent(SyncY);
        InfoX=Percent(InfoX); InfoY=Percent(InfoY); RouteX=Percent(RouteX); RouteY=Percent(RouteY);
        MenuX=Percent(MenuX); MenuY=Percent(MenuY);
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

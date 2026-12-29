using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.CompilerServices;

[assembly:InternalsVisibleTo("Tests")]
namespace StrafeAnalyzer.Launcher;

internal sealed class MainForm : Form {
    static readonly Color Ink=Color.FromArgb(8,12,19), Paper=Color.FromArgb(190,205,220),
        Accent=Color.FromArgb(244,181,54), Panel=Color.FromArgb(15,23,35), Muted=Color.FromArgb(132,158,188);
    readonly Timer monitor=new Timer {Interval=16};
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Settings cfg;
    readonly Dashboard view;
    readonly Hud hud;
    readonly Label state,detail,folder,activity;
    readonly Button enable,record,server,copy;
    LocalServer detected;
    readonly CheckBox automatic;
    readonly HashSet<int> held=new HashSet<int>();
    Stage stage;
    Process game;
    Session session;
    Recording writer;
    string recorded, blocked, lastMessage;
    long nextScan;
    bool wanted, disabled;
    Playback playback;
    LayoutEditor options;
    public MainForm() {
        Text="spicy's strafe analyzer   /   local";
        BackColor=Ink; ForeColor=Paper; Font=new Font("Segoe UI",10);
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false; StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.None;
        ClientSize=new Size(604,361);
        try { cfg=Settings.Load(Local.Config); }
        catch(Exception ex) { Local.Log(ex.Message); cfg=new Settings(); }
        view=new Dashboard(cfg); hud=new Hud(view,Save,CloseEditor);
        Caption("Strafe Analyzer",20,15,350,34,Paper,17);
        Caption("SOURCE    /    LOCAL     x64",375,24,210,25,Muted,10);
        state=Caption("",22,64,562,30,Accent,14);
        detail=Caption("",22,97,560,49,Paper);
        Caption("Локальный сервер  /  IPv4 и порт",22,151,300,23,Muted);
        folder=Caption("Поиск сервера…",22,176,301,24,Paper);
        copy=ActionButton("Копировать",326,155,128,42,CopyAddress);
        copy.Enabled=false;
        server=ActionButton("Папка…",462,155,120,42,ChooseServer);
        automatic=new CheckBox {Text="Автоматически включать при запуске CS:S с -insecure",Checked=cfg.Auto,Bounds=new Rectangle(22,208,558,27)};
        Controls.Add(automatic);
        automatic.CheckedChanged+=(_,_)=> {
            cfg.Auto=automatic.Checked;
            if(cfg.Auto) { wanted=true; disabled=false; }
            Save(); nextScan=0;
        };
        enable=ActionButton("Enable",22,249,168,45,Toggle);
        enable.Font=new Font(Font.FontFamily,13);
        record=ActionButton("F1   Запись",199,249,119,45,ToggleRecording);
        ActionButton("Повтор…",327,249,114,45,OpenRun);
        ActionButton("Ins   Меню",450,249,132,45,Options);
        activity=Caption("F1 / F2   запись     ·     F3   убрать маршрут     ·     Ins   настройки",22,315,565,34,Muted);
        wanted=cfg.Auto;
        Set(Stage.Missing,"Игра не обнаружена","Запустите CS:S x64 с -insecure в оконном режиме.");
        monitor.Tick+=(_,_)=>UpdateSession();
        Shown+=(_,_)=>monitor.Start();
        FormClosing+=(_,_)=> {
            monitor.Stop(); Disconnect(); Save(); hud.Dispose(); view.Dispose();
        };
    }
    Label Caption(string text,int x,int y,int w,int h,Color color,float size=10) {
        var label=new Label {Text=text,Bounds=new Rectangle(x,y,w,h),ForeColor=color,Font=new Font(Font.FontFamily,size),AutoEllipsis=true};
        Controls.Add(label); return label;
    }
    Button ActionButton(string text,int x,int y,int w,int h,Action action) {
        var button=new Button {Text=text,Bounds=new Rectangle(x,y,w,h),BackColor=Panel,ForeColor=Accent,FlatStyle=FlatStyle.Flat};
        button.FlatAppearance.BorderColor=Color.FromArgb(75,96,119);
        button.Click+=(_,_)=>Guard(action);
        Controls.Add(button); return button;
    }
    void Guard(Action action) {
        try { action(); } catch(Exception ex) { Local.Log(ex.ToString()); MessageBox.Show(this,ex.Message,Text); }
    }
    void Save() {
        try { cfg.Save(Local.Config); }
        catch(Exception ex) { Local.Log(ex.Message); activity.Text="Ошибка сохранения • "+ex.Message; }
    }
    void Set(Stage value,string title,string message) {
        stage=value;
        state.Text=title; detail.Text=message;
        state.ForeColor=value==Stage.Ready ? cfg.Synced : value is Stage.Error or Stage.Incompatible ? cfg.Lost : Accent;
        enable.Text=wanted?"Disable":"Enable";
        enable.Enabled=playback==null;
        server.Enabled=playback==null;
        record.Enabled=value==Stage.Ready;
        if(lastMessage==title+message) return;
        lastMessage=title+message;
        Local.Log(value+" | "+title+" | "+message);
    }
    void CopyAddress() {
        var current=LocalServer.Find(cfg.Server,out _);
        if(detected==null || !detected.SameAs(current)) { nextScan=0; return; }
        Clipboard.SetText("connect "+current.Endpoint);
        activity.Text="Скопировано   ·   connect "+current.Endpoint;
    }
    void ChooseServer() {
        using var picker=new FolderBrowserDialog {Description="Выберите каталог, содержащий cstrike",SelectedPath=cfg.Server,ShowNewFolderButton=false};
        if(picker.ShowDialog(this)!=DialogResult.OK) return;
        cfg.Server=picker.SelectedPath;
        Save(); nextScan=0;
    }
    void Toggle() {
        wanted=!wanted; disabled=!wanted;
        if(!wanted) {
            automatic.Checked=false;
            EndFeed();
            Set(Stage.Disabled,"Анализатор отключён","Нажмите Enable для включения.");
        }
        nextScan=0;
    }
    void EndFeed() {
        StopRecording(); session?.Dispose(); session=null; HideHud(); view.Reset();
    }
    void Disconnect() {
        EndFeed(); game?.Dispose(); game=null; blocked=null;
    }
    void Scan() {
        detected=LocalServer.Find(cfg.Server,out bool ambiguous,out bool running);
        if(session!=null && !session.Server.SameAs(detected)) EndFeed();
        copy.Enabled=detected!=null;
        folder.Text=detected?.Endpoint ?? (ambiguous?"Несколько серверов — выберите папку":
            running?"SRCDS найден, нет адреса от плагина":"Сервер SRCDS не запущен");
        if(game!=null && game.HasExited) { Disconnect(); wanted=cfg.Auto; }
        if(game==null) {
            game=Game.Find();
            if(game==null) { Set(Stage.Missing,"Игра не обнаружена",wanted?"Ожидание запуска CS:S x64 с -insecure.":"Запустите CS:S x64 с -insecure в оконном режиме."); return; }
            try {
                string root=Game.Verify(game);
                if(!Game.Compatible(root)) blocked="Версия client.dll не прошла проверку совместимости.";
            } catch { game.Dispose(); game=null; throw; }
        }
        game.Refresh();
        if(blocked!=null) { Set(Stage.Incompatible,"Несовместимая версия",blocked); return; }
        if(!wanted) {
            Set(disabled?Stage.Disabled:Stage.Detected,disabled?"Анализатор отключён":"Игра обнаружена","CS:S x64   ·   -insecure   ·   PID "+game.Id);
            return;
        }
        if(detected==null) {
            Set(Stage.Initializing,"Поиск локального сервера",ambiguous?"Выберите папку нужного сервера.":
                running?"Проверьте -insecure и sv_lan 1 на сервере. В его консоли выполните sm plugins info strafe_local.":
                "Запустите srcds.exe или srcds_win64.exe с -insecure и +sv_lan 1. Для старых плагинов BHOP используйте srcds.exe.");
            return;
        }
        if(session==null) {
            session=new Session(detected);
            Local.Log("SRCDS • "+detected.Endpoint);
            Set(Stage.Loaded,"Модуль анализа загружен","StrafeAnalyzer.Core x64   ·   проверка канала SourceMod");
        }
    }
    bool Edge(Keys key) {
        int id=(int)key;
        if(Game.Pressed(id)) return held.Add(id);
        held.Remove(id); return false;
    }
    void UpdateSession() {
        if(playback!=null) return;
        try {
            if(game!=null && game.HasExited) nextScan=0;
            if(clock.ElapsedMilliseconds>=nextScan) {
                nextScan=clock.ElapsedMilliseconds+1100; Scan();
                if(stage==Stage.Loaded) return;
            }
            if(session==null || game==null) return;
            var ticks=session.Read(out bool reset);
            if(reset) {
                StopRecording(); view.Reset(); view.Map=session.Map;
                Local.Log("New stream • "+view.Map);
            }
            if(ticks!=null) foreach(var tick in ticks) {
                if(view.Paused) continue;
                if(view.Engine.Add(tick)!=null) writer?.Add(tick);
            }
            if(!session.Fresh || view.Engine.Latest==null) {
                if(stage==Stage.Ready) { StopRecording(); view.Reset(); }
                HideHud();
                if(session.Timeout) Set(Stage.Error,"Нет свежих тиков","В консоли игры выполните connect "+session.Server.Endpoint+" и войдите в команду. Ожидание продолжается.");
                else Set(Stage.Initializing,"Инициализация анализатора","Ожидание команд живого игрока на локальном сервере.");
                return;
            }
            if(stage!=Stage.Ready || reset) Set(Stage.Ready,"Анализатор готов",view.Map+"   ·   "+(1/view.Engine.Latest.Tick.Interval).ToString("0.#")+" Hz   ·   SourceMod");
            if(!Game.Visible(game,out var area,hud.Editing?hud.Handle:IntPtr.Zero)) { HideHud(); return; }
            if(hud.Bounds!=area) hud.Bounds=area;
            if(!hud.Visible) hud.Show();
            if(Edge(Keys.Insert)) {
                if(hud.Editing) CloseEditor(); else hud.Edit(true);
            }
            hud.Invalidate();
            if(hud.Editing) return;
            if(Edge(Keys.F1) && writer==null) ToggleRecording();
            if(Edge(Keys.F2)) StopRecording();
            if(Edge(Keys.F3) && writer==null) { view.Reference=Array.Empty<Sample>(); activity.Text="Маршрут скрыт. Файл сохранён."; }
            if(Edge(Keys.Pause) && writer==null) {
                if(view.Paused) view.Reset(); else view.Paused=true;
            }
        } catch(Exception ex) {
            Disconnect();
            Set(Stage.Error,"Ошибка инициализации",ex.Message);
            nextScan=clock.ElapsedMilliseconds+2000;
        }
    }
    void ToggleRecording() {
        if(writer!=null) { StopRecording(); return; }
        if(stage!=Stage.Ready || view.Paused) return;
        Directory.CreateDirectory(Local.Runs);
        recorded=Path.Combine(Local.Runs,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".sal");
        writer=new Recording(recorded,view.Map);
        view.Recording=true;
        record.Text="F2   Стоп"; activity.Text="REC    "+Path.GetFileName(recorded);
        Local.Log(activity.Text);
    }
    void StopRecording() {
        if(writer==null) return;
        var file=writer; writer=null; view.Recording=false; record.Text="F1   Запись";
        try {
            file.Dispose();
            view.Reference=ReadRun(recorded,out view.ReferenceMap);
            activity.Text="Сохранено   "+Path.GetFileName(recorded)+"    ·    "+view.Reference.Length+" тиков";
        } catch(Exception ex) { activity.Text=ex.Message; }
        Local.Log(activity.Text);
    }
    Sample[] ReadRun(string path,out string map) {
        string name="";
        var source=path.EndsWith(".replay",StringComparison.OrdinalIgnoreCase)
            ? Shavit.Load(path,m=>name=m,cfg.ReplayAirAccel,cfg.ReplayGravity)
            : Recording.Load(path,m=>name=m);
        var analyzer=new Analyzer(2048,32,cfg.LossTolerance,cfg.Smooth);
        var samples=new List<Sample>();
        foreach(var t in source) {
            if(samples.Count>=1000000) throw new InvalidDataException("Просмотр ограничен миллионом тиков.");
            var s=analyzer.Add(t);
            if(s==null) throw new InvalidDataException("Нарушена последовательность тиков.");
            samples.Add(s);
        }
        if(samples.Count==0) throw new InvalidDataException("Нет тиков.");
        map=name; return samples.ToArray();
    }
    void OpenRun() {
        if(playback!=null) { playback.Activate(); return; }
        if(writer!=null) StopRecording();
        using var dialog=new OpenFileDialog {InitialDirectory=Local.Runs,Filter="Strafe Analyzer / shavit v12|*.sal;*.replay"};
        if(dialog.ShowDialog(this)!=DialogResult.OK) return;
        var samples=ReadRun(dialog.FileName,out var map);
        EndFeed();
        view.Reference=samples; view.ReferenceMap=view.Map=map;
        view.Replay=true; view.Estimated=dialog.FileName.EndsWith(".replay",StringComparison.OrdinalIgnoreCase);
        playback=new Playback(view,samples,Save) {Text=Path.GetFileName(dialog.FileName)+"   ·   "+map};
        copy.Enabled=false; folder.Text="Просмотр повтора";
        playback.FormClosed+=(_,_)=> {
            playback=null; view.Replay=view.Estimated=false; view.Reset(); nextScan=0;
        };
        Set(Stage.Replay,"Локальный повтор",view.Estimated?"shavit v12 • скорость по координатам, физика из настроек":"Закройте окно повтора для возврата к игре.");
        playback.Show();
    }
    void HideHud() {
        hud.Edit(false); hud.Hide(); held.Clear();
    }
    void CloseEditor() {
        hud.Edit(false);
        Game.ReturnFocus(game,hud.Handle);
    }
    void Options() {
        if(options?.Visible==true) { options.SetOpen(false); return; }
        if(playback!=null) { playback.Activate(); playback.ToggleEditor(); return; }
        if(stage==Stage.Ready && Game.Visible(game,out var area,Handle)) {
            hud.Bounds=area;
            if(!hud.Visible) hud.Show();
            hud.Edit(true);
            return;
        }
        options??=new LayoutEditor(this,view,()=>ClientSize,Save,Options);
        options.SetOpen(true);
    }
}

internal sealed class Playback : Form {
    readonly Dashboard view;
    readonly Sample[] samples;
    readonly TrackBar slider;
    readonly Timer timer=new Timer {Interval=16};
    readonly Stopwatch clock=new Stopwatch();
    int index=-1, start;
    readonly LayoutEditor editor;
    Size Viewport=>new Size(ClientSize.Width,ClientSize.Height-82);
    public Playback(Dashboard dashboard,Sample[] data,Action save) {
        view=dashboard; samples=data;
        ClientSize=new Size(1120,730); MinimumSize=new Size(760,560);
        StartPosition=FormStartPosition.CenterScreen; DoubleBuffered=true; BackColor=Color.FromArgb(26,35,47);
        slider=new TrackBar {Dock=DockStyle.Bottom,Minimum=0,Maximum=data.Length-1,TickStyle=TickStyle.None};
        var play=new Button {Dock=DockStyle.Bottom,Height=34,Text="▶   Воспроизвести",ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
        Controls.Add(slider); Controls.Add(play);
        editor=new LayoutEditor(this,view,()=>Viewport,save,ToggleEditor);
        void Stop() { timer.Stop(); clock.Reset(); play.Text="▶   Воспроизвести"; }
        play.Click+=(_,_)=> {
            if(timer.Enabled) { Stop(); return; }
            if(slider.Value==slider.Maximum) slider.Value=0;
            start=slider.Value; clock.Restart(); timer.Start(); play.Text="Ⅱ   Пауза";
        };
        timer.Tick+=(_,_)=> {
            slider.Value=Math.Min(slider.Maximum,start+(int)(clock.Elapsed.TotalSeconds/samples[start].Tick.Interval));
            if(slider.Value==slider.Maximum) Stop();
        };
        slider.Scroll+=(_,_)=>Stop();
        slider.ValueChanged+=(_,_)=>Seek(slider.Value);
        FormClosed+=(_,_)=>timer.Dispose();
        slider.Value=slider.Maximum;
        Seek(slider.Value);
    }
    void Seek(int n) {
        if(n<index || n-index>2048 || view.Engine.Latest==null) { view.Reset(); index=Math.Max(-1,n-2048); }
        while(index<n) {
            var sample=samples[++index];
            if(sample.Break) view.Engine.Reset();
            view.Engine.History.Add(sample);
            if(sample.Latency.HasValue) view.Engine.Switches.Add(sample);
        }
        Invalidate();
    }
    internal void ToggleEditor()=>editor.SetOpen(!editor.Visible);
    protected override bool ProcessCmdKey(ref Message msg,Keys key) {
        if(key==Keys.Insert) { if((msg.LParam.ToInt64() & (1L<<30))==0) ToggleEditor(); return true; }
        return base.ProcessCmdKey(ref msg,key);
    }
    protected override void OnPaint(PaintEventArgs e) => view.Render(e.Graphics,Viewport,editor?.Visible==true);
}

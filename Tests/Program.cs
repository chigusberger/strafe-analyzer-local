using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Text;
using System.Net;
using System.Collections.Generic;
using StrafeAnalyzer;
using StrafeAnalyzer.Launcher;
using static StrafeAnalyzer.Buttons;
using static System.Math;
using Forms=System.Windows.Forms;

static class Program {
    static int checks;
    static void Check(bool success,string label) {
        if(!success) throw new Exception("FAIL "+label);
        checks++;
    }
    static void Near(double a,double b,string test)=>Check(Abs(a-b)<0.0001,test+" "+a+" vs "+b);
    static Tick T(int n,float yaw=0,Buttons keys=Left,float speed=300,bool ground=false,float rate=100) =>
        new Tick {Number=n,Command=n,Interval=1/rate,Time=n/rate,Yaw=yaw,Keys=keys,Vx=speed,Ground=ground,AirAccel=10,Gravity=800};
    static void Movement() {
        var expected=new[]{Direction.None,Direction.Forward,Direction.Back,Direction.Left,Direction.Right,Direction.ForwardLeft,Direction.ForwardRight,
            Direction.BackLeft,Direction.BackRight,Direction.Counter,Direction.Counter};
        int i=0;
        foreach(var keys in new Buttons[]{0,Forward,Back,Left,Right,Forward|Left,Forward|Right,Back|Left,Back|Right,Left|Right,Forward|Back})
            Check(Analyzer.KeyDirection(keys)==expected[i++],"key "+keys);
        Near(Analyzer.Wrap(358),-2,"wrap"); Near(Analyzer.Wrap(-358),2,"wrap reverse");
        Near(Analyzer.Wrap(1081),1,"multiple turns"); Near(Analyzer.Wrap(180),180,"boundary");
        foreach(float rate in new[]{66f,100f,1f/0.015f}) {
            var a=new Analyzer(4,2,1);
            Tick Frame(int n,float yaw,Buttons keys,float v,bool ground=false)=>T(n,yaw,keys,v,ground,rate);
            var first=Frame(1,179,Left,300,true); first.Vy=400;
            var s=a.Add(first);
            Near(s.Speed,500,"horizontal");
            Near(s.Ideal,Atan2(300/rate,500)*180/PI,"perf "+rate);
            s=a.Add(Frame(2,-179,Left|Jump,499,true));
            Check(s.Mouse==Direction.Left && s.State==Sync.Synced && s.Strafe==Direction.Left && !s.Lost,"left/tolerance");
            Near(s.Delta,2,"left Δ");
            var jump=Frame(3,-178,Left|Jump,498); jump.Vz=270;
            s=a.Add(jump);
            Check(s.Jumps==1 && s.Takeoff && !s.Lost,"takeoff + one-tick loss tolerance");
            Near(s.Ideal,1.18,"prespeed");
            s=a.Add(Frame(4,-179,Left,490));
            Check(s.Lost && s.State==Sync.Missed && s.Strafes==0,"mouse early");
            s=a.Add(Frame(5,179,Right|Forward,495));
            Check(s.Mouse==Direction.Right && s.Strafe==Direction.Right && s.Strafes==1 && s.Latency==1,"late diagonal");
            s=a.Add(Frame(6,178,Left,500));
            Check(s.State==Sync.Missed,"key early");
            s=a.Add(Frame(7,179,Left,500));
            Check(s.Latency==-1 && s.Strafes==2 && s.Grade==Timing.Perfect,"one tick lead is perfect");
            var turn=Coaching.LastTurn(a.History.Last(4));
            Check(turn?.side==Direction.Right,"completed right strafe");
            Check(s.CompletedTurn==turn,"dial captures completed turn");
            Near(turn.Value.angle,3,"sum of wrapped turns");
            Near(turn.Value.ideal,a.History[1].Ideal+a.History[2].Ideal,"sum of targets");
            Check(Coaching.LastTurn(a.History.Last(2))==null,"ignore incomplete turn");
            s=a.Add(Frame(8,178,Right,500));
            Check(s.Latency==0 && s.Strafes==3 && s.Grade==Timing.Late && SyncTiming.Error(0)==1,"zero is late");
            Check(a.History.Count==4 && a.History[0].Tick.Number==5 && a.Switches.Count==2 && a.Switches[0].Latency==-1,"ring");
            Check(a.Add(Frame(9,179,Left|Right,500)).State==Sync.Counter,"counter");
            Check(a.Add(Frame(10,179,0,500)).Mouse==Direction.None,"no movement");
            Check(a.Add(Frame(10,179,0,500))==null,"duplicate");
            Check(a.Add(Frame(13,1,0,0)).Break && a.Switches.Count==0 && !a.Latest.CompletedTurn.HasValue,"gap");
            a.Reset(); a.Add(Frame(1,0,0,0,true));
            Check(!a.Add(Frame(2,0,0,0)).Takeoff,"walked off ledge");
        }
        Check(SyncTiming.Grade(-2)==Timing.Early && SyncTiming.Error(-2)==-1 && SyncTiming.Error(-1)==0
            && SyncTiming.Error(1)==2 && new Sample().Grade==null,"signed error against -1");
        var engine=new Analyzer();
        Check(engine.Add(null)==null,"missing");
        foreach(float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity}) {
            Check(engine.Add(T(1,bad))==null && engine.Add(T(1,0,Left,bad))==null,"bad float");
            var invalid=T(1); invalid.Interval=bad;
            Check(engine.Add(invalid)==null,"bad interval");
        }
        var zero=T(1,0,0,0); zero.Interval=0;
        Check(engine.Add(zero)==null,"zero dt"); zero.Interval=0.01f; zero.AirAccel=0;
        Near(engine.Add(zero).Ideal,0,"zero speed and acceleration");
        Near(Analyzer.Perfect(300,0.01,1000),5.710593,"cap");
        engine.Reset();
        engine.Add(T(1)); engine.Add(T(2,2));
        engine.Add(T(3,1.99f,Right));
        Check(engine.Add(T(4,1,Right)).RiseTicks==1,"80 percent");
        Near(Coaching.DeadHalfAngle(60),60,"dead zone");
        var launch=T(1); launch.Vz=270; launch.SideMove=-450;
        Near(Coaching.WishYaw(launch),90,"acceleration direction");
        Check(Coaching.FlightDistance(new Analyzer().Add(launch),0)>195,"flat flight");
        Console.WriteLine("PASS movement, synchronization, invalid and missing inputs, 66 / 66.67 / 100 Hz");
    }
    static void BatchedCommands() {
        var a=new Analyzer();
        Tick Frame(int command,int serverTick,float time,float yaw,Buttons keys,bool ground=false) {
            var t=T(command,yaw,keys,700,ground);
            t.Number=serverTick; t.Time=time;
            return t;
        }
        a.Add(Frame(1,100,1f,179,Left,true));
        a.Add(Frame(2,100,1.08f,-179,Left|Jump,true));
        var jump=Frame(3,101,1.01f,-177,Left|Jump);
        jump.Vz=290;
        var s=a.Add(jump);
        Check(!s.Break && s.Takeoff && s.Jumps==1 && s.Delta==2,"takeoff during game time rollback");
        a.Add(Frame(4,103,1.03f,-175,Left));
        a.Add(Frame(5,103,1.11f,-176,Left));
        s=a.Add(Frame(6,104,1.04f,-178,Right));
        Check(a.History.Count==6 && a.Switches.Count==1 && s.Latency==1 && s.Jumps==1 && s.Strafes==1,
            "batched commands preserve graph, sync and counters");
        Check(a.Add(Frame(7,1,1.05f,0,Left)).Break && a.Switches.Count==0,"server tick rewind");
        var changed=T(8,rate:66);
        Check(a.Add(changed).Break,"tick interval change");
        Console.WriteLine("PASS batched SRCDS commands and non-monotonic game time");
    }
    static MemoryStream Packet(int last,int epoch=2,int lease=1) {
        var m=new MemoryStream();
        var w=new BinaryWriter(m,Encoding.UTF8,true);
        w.Write(Wire.Magic); w.Write(lease); w.Write(epoch); w.Write(last);
        w.Write(Encoding.ASCII.GetBytes("bhop_test"));
        for(int i=1;i<=last;i++) {
            m.Position=Wire.Header+(i-1)%Wire.Slots*Wire.SlotSize;
            w.Write(i); w.Write(epoch); Wire.Write(w,T(i)); w.Write(lease); w.Write(i);
        }
        return m;
    }
    static void Transport(string tmp) {
        Check(LocalServer.IsServerImage(@"C:\BHOP\srcds.exe"),"Source dedicated server x86");
        Check(LocalServer.IsServerImage(@"C:\BHOP\SRCDS_WIN64.EXE"),"Source dedicated server x64");
        Check(!LocalServer.IsServerImage("cstrike_win64.exe") && !LocalServer.IsServerImage("srcds.exe.bak")
            && !LocalServer.IsServerImage(null),"reject other images");
        var feed=new Feed(1);
        Check(feed.Poll(Packet(2,2,3),out _).Count==0,"old lease");
        var half=Packet(3); half.SetLength(half.Length-2);
        Check(feed.Poll(half,out _).Count==0,"partial write");
        var batch=feed.Poll(Packet(3),out bool reset);
        Check(reset && batch.Count==3 && batch[2].Number==3 && feed.Map=="bhop_test","packet");
        Check(feed.Poll(Packet(3),out reset).Count==0 && !reset,"no duplicate");
        Check(feed.Poll(Packet(4),out reset).Count==1 && !reset,"append");
        Check(feed.Poll(Packet(1,4),out reset).Count==1 && reset,"reconnect");
        Check(feed.Poll(Packet(2100,4),out reset).First().Command==53 && reset,"overrun");
        string dir=Path.Combine(tmp,"cstrike","addons","sourcemod");
        Directory.CreateDirectory(Path.Combine(dir,"plugins")); Directory.CreateDirectory(Path.Combine(dir,"data"));
        File.WriteAllText(Path.Combine(dir,"plugins","strafe_local.smx"),"test");
        string request=Path.Combine(dir,"data","strafe_local.request");
        string info=Path.Combine(dir,"data","strafe_local.endpoint");
        var addresses=new[]{IPAddress.Parse("192.168.22.9")};
        LocalServer Probe(int ip,int port,int magic=LocalServer.Magic) {
            using(var w=new BinaryWriter(File.Create(info))) { w.Write(magic); w.Write(ip); w.Write(port); }
            return LocalServer.Read(tmp,DateTime.MinValue,addresses);
        }
        var loop=Probe(0x7f000002,28437);
        Check(loop?.Endpoint=="127.0.0.2:28437","non-default loopback address and port");
        int lan=unchecked((int)0xc0a81609);
        var server=Probe(lan,30219);
        Check(server?.Endpoint=="192.168.22.9:30219","LAN byte order");
        Check(!server.SameAs(loop) && !server.SameAs(Probe(lan,30220)),"server and port change");
        Check(Probe(lan+1,30219)==null && Probe(0,30219)==null,"reject unassigned IPs");
        Check(Probe(lan,-1)==null && Probe(lan,65536)==null && Probe(lan,0)==null,"invalid port");
        Check(Probe(lan,30219,0)==null,"bad advertisement");
        File.WriteAllBytes(info,new byte[7]);
        Check(LocalServer.Read(tmp,DateTime.MinValue,addresses)==null,"partial endpoint");
        server=Probe(lan,30219);
        Check(LocalServer.Read(tmp,DateTime.UtcNow.AddSeconds(1),addresses)==null,"stale endpoint");
        var servers=new List<LocalServer>{server};
        Check(LocalServer.Select(servers,"")==server,"automatic folder");
        servers.Add(new LocalServer(tmp+"-other",0,lan,30101));
        Check(LocalServer.Select(servers,"")==null && LocalServer.Select(servers,tmp)==server,"ambiguous server");
        servers.Add(new LocalServer(tmp,10,lan,30102));
        Check(LocalServer.Select(servers,tmp)==null,"cannot share one SourceMod data directory");
        Check(!server.SameAs(new LocalServer(tmp,10,lan,30219)),"restart invalidates the previous session");
        using(var session=new Session(server)) {
            Check(session.Read(out _)==null && !session.Fresh,"no data");
            byte[] hello=File.ReadAllBytes(request);
            int id=BitConverter.ToInt32(hello,0);
            Check(hello.Length==20 && BitConverter.ToInt32(hello,8)==LocalServer.Magic &&
                BitConverter.ToInt32(hello,12)==lan && BitConverter.ToInt32(hello,16)==30219,"lease matches endpoint");
            File.WriteAllBytes(Path.Combine(dir,"data","strafe_local.bin"),Packet(5,4,id).ToArray());
            Check(session.Read(out reset).Count==5 && reset && session.Fresh,"live handshake");
        }
        Check(!File.Exists(request),"request removed");
        Check(Game.Insecure("\"c:\\game path\\cstrike_win64.exe\" -insecure +map de_dust2"),"insecure");
        foreach(string args in new[]{"","game -secure","game -insecure -secure","game -insecureX","game \"name -insecure\""})
            Check(!Game.Insecure(args),"fail closed "+args);
        Console.WriteLine("PASS protocol framing, rollover, server lease, launch gate");
    }
    static void Persistence(string tmp) {
        var path=Path.Combine(tmp,"run.sal");
        using(var run=new Recording(path,"bhop_тест")) for(int i=1;i<=1024;i++) run.Add(T(i,i,Left|Duck));
        var samples=Recording.Load(path,m=>Check(m=="bhop_тест","map encoding")).ToArray();
        Check(samples.Length==1024 && samples[1000].Duck && samples[1000].Yaw==1001,"record");
        using(var f=File.OpenWrite(path)) f.SetLength(f.Length-1);
        try { Recording.Load(path,_=>{}).ToArray(); Check(false,"truncated"); } catch(InvalidDataException) { checks++; }
        string file=Path.Combine(tmp,"settings.xml");
        var cfg=new Settings { Ideal=Color.Tomato,History=0,Auto=true,AutoScale=false,Mode=Mode.KZ,GraphY=60,PathStyle=PathStyle.Dots };
        cfg.Save(file); cfg.SyncX=90; cfg.Save(file);
        var c=Settings.Load(file);
        Check(!c.AutoScale,"manual graph scale saved");
        Check(c.Auto && c.History==4 && c.Ideal.ToArgb()==Color.Tomato.ToArgb() && c.SyncX==90 && c.Mode==Mode.KZ && c.GraphY==60 && c.PathStyle==PathStyle.Dots,"settings");
        Console.WriteLine("PASS binary recording and settings round trip");
    }
    static void Layout(string tmp) {
        var cfg=new Settings();
        using var dash=new Dashboard(cfg);
        for(int i=1;i<=100;i++) dash.Engine.Add(T(i));
        using var b=new Bitmap(1280,720);
        using var g=Graphics.FromImage(b);
        void Draw()=>dash.Render(g,b.Size,true);
        Draw();
        foreach(var id in new[]{Widget.Graph,Widget.Info,Widget.Route,Widget.Sync}) {
            var box=dash.Bounds[(int)id];
            Check(dash.Hit(new Point(box.X+8,box.Y+10))==id,"hit "+id);
            box.Location=new Point(413,275);
            dash.Move(id,box,b.Size); Draw();
            Check(dash.Bounds[(int)id]==box,"drag "+id);
            box.Location=new Point(-800,1000);
            dash.Move(id,box,b.Size); Draw();
            Check(dash.Bounds[(int)id].Left==0 && dash.Bounds[(int)id].Bottom==720,"clamp "+id);
            if(id==Widget.Graph) Check(!cfg.Centered,"release graph centering");
            cfg.ResetLayout(); Draw();
        }
        dash.Move(Widget.Menu,new Rectangle(127,64,399,410),b.Size);
        dash.Move(Widget.Graph,new Rectangle(245,158,449,258),b.Size);
        var path=Path.Combine(tmp,"layout.xml");
        cfg.Save(path);
        var restored=Settings.Load(path);
        Check(restored.MenuY==cfg.MenuY && restored.MenuX==cfg.MenuX && restored.GraphX==cfg.GraphX
            && restored.GraphY==cfg.GraphY && !restored.Centered,"fractional positions persist");
        cfg.SyncTrainer=false; Draw();
        Check(dash.Bounds[(int)Widget.Sync].IsEmpty,"hidden panel hit area removed");
        cfg.ResetLayout();
        Check(!cfg.SyncTrainer && cfg.Centered && cfg.GraphY==80 && cfg.MenuX==50,"reset positions only");
        cfg.RouteScale=75; cfg.StatsScale=150; cfg.GraphOpacity=40; cfg.MenuOpacity=1;
        cfg.Save(path);
        var saved=Settings.Load(path);
        Check(saved.MenuOpacity==50 && saved.GraphOpacity==40 && saved.RouteScale==75 && saved.StatsScale==150,"appearance roundtrip");
        g.Clear(Color.White); Draw();
        var route=dash.Bounds[(int)Widget.Route];
        var graph=dash.Bounds[(int)Widget.Graph];
        Check(route.Width==159 && dash.Bounds[(int)Widget.Info].Width==423 && graph.Width==449,"independent panel sizing");
        var pixel=b.GetPixel(graph.Left+4,graph.Top+4);
        Check(pixel.R>140 && pixel.R<180,"translucent replay graph");
        File.WriteAllText(path,"<Settings><GraphX>33</GraphX></Settings>");
        var legacy=Settings.Load(path);
        Check(legacy.GraphX==33 && legacy.GraphScale==100 && legacy.MenuOpacity==100,"legacy profile defaults");
        Console.WriteLine("PASS HUD hit testing, drag, edges, saved layout and reset");
    }
    static void Visuals(string screenshots) {
        var red=Color.FromArgb(255,87,92);
        var yellow=Color.FromArgb(255,218,49);
        var expected=new[]{red,red,yellow,Color.FromArgb(83,202,255),Color.White,Color.FromArgb(72,235,128),yellow,yellow,red,red};
        for(int i=0;i<expected.Length;i++) Check(Dashboard.OffsetColor(i-5)==expected[i],"offset color "+(i-5));
        Near(Dashboard.Sweep(50,100),67.5,"short turn");
        Near(Dashboard.Sweep(100,100),135,"target at twelve");
        Near(Dashboard.Sweep(150,100),202.5,"overturn");
        Near(Dashboard.Sweep(400,100),270,"capped arc");
        Near(Dashboard.Sweep(10,0),0,"missing target");
        Console.WriteLine("PASS sync color boundaries and strafe dial");
        var cfg=new Settings();
        using var dash=new Dashboard(cfg);
        dash.Map="bhop_test";
        for(int i=1;i<200;i++) {
            float yaw=(float)(Sin(i/6.0)*24);
            var t=T(i,yaw,Cos((i-2)/6.0)>0?Left:Right,380+i*2,i%50==1);
            t.X=i*3; t.Y=yaw*4; t.Vz=270-(i%50)*8; t.SideMove=450; t.FpsMax=300;
            if(i%50==2) t.Keys|=Jump;
            dash.Engine.Add(t);
        }
        var history=dash.Engine.History.Last(200);
        using(var replay=new Playback(dash,history,()=>cfg.Clamp())) {
            replay.StartPosition=Forms.FormStartPosition.Manual;
            replay.Location=new Point(-30000,-30000); replay.ShowInTaskbar=false;
            replay.Show(); replay.ToggleEditor();
            var editor=replay.Controls.OfType<LayoutEditor>().Single();
            var buttons=editor.Controls.OfType<Forms.Button>().ToArray();
            var page=editor.Controls.OfType<Forms.Panel>().Single();
            foreach(var tab in new[]{"Graphs","Position","Route","Colors","Appearance","Panels"}) {
                buttons.Single(b=>b.Text==tab).PerformClick();
                if(tab=="Appearance") {
                    var fields=page.Controls.OfType<Forms.NumericUpDown>().ToArray();
                    Check(fields.Length==10,"scale and opacity for five panels");
                    fields.Single(n=>n.AccessibleName=="Graph scale (%)").Value=125;
                    fields.Single(n=>n.AccessibleName=="Sync opacity (%)").Value=50;
                    Check(cfg.GraphScale==125 && cfg.SyncOpacity==50 && cfg.RouteOpacity==100,"independent styles");
                    cfg.GraphScale=cfg.SyncOpacity=100;
                }
                Check(editor.Visible && page.Controls.Count>0 && replay.ClientRectangle.Contains(editor.Bounds),"settings tab "+tab);
            }
            var details=(Forms.CheckBox)page.Controls["Details"];
            Check(!page.Controls["CoachingStats"].Visible && !page.Controls["JumpEstimate"].Visible,"minimal HUD");
            details.Checked=true;
            Check(cfg.Details && page.Controls["CoachingStats"].Visible && page.Controls["JumpEstimate"].Visible,"optional hints");
            details.Checked=false;
            replay.ToggleEditor();
            Check(!editor.Visible,"close settings");
            replay.Close();
        }
        Check(Coaching.Range(history,6)>0 && Coaching.Sensitivity(history)>0,"recommendation");
        Check(Coaching.Tempo(dash.Engine.Switches.Last(8))>0,"tempo");
        using(var zoom=new Dashboard(new Settings { VelocityGraph=false, DirectionGraph=false, ScrollGraph=false })) {
            for(int i=1;i<=100;i++) zoom.Engine.Add(T(i,2*i,Left,830));
            using var b=new Bitmap(1280,720);
            using(var g=Graphics.FromImage(b)) zoom.Render(g,b.Size);
            Check(b.GetPixel(640,570).ToArgb()==cfg.Synced.ToArgb(),"two-degree turns visible at high speed");
        }
        foreach(GraphStyle style in Enum.GetValues(typeof(GraphStyle))) {
            cfg.Style=style;
            using var b=new Bitmap(1280,720);
            using(var g=Graphics.FromImage(b)) { g.Clear(Color.FromArgb(43,54,66)); dash.Render(g,b.Size); }
            Check(b.GetPixel(640,600).ToArgb()!=Color.FromArgb(43,54,66).ToArgb(),"render "+style);
            if(screenshots!=null && style==GraphStyle.Filled) b.Save(Path.Combine(screenshots,"hud.png"));
        }
        if(screenshots!=null) {
            using var form=new MainForm();
            form.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
            form.Location=new Point(-30000,-30000); form.ShowInTaskbar=false;
            form.Show(); form.Update();
            using var b=new Bitmap(form.Width,form.Height);
            form.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));
            b.Save(Path.Combine(screenshots,"launcher.png")); form.Close();
        }
        Console.WriteLine("PASS offscreen WinForms HUD, 4 graph styles");
    }
    static void Extra(string path) {
        if(path.StartsWith("--server=")) {
            var actual=LocalServer.Find("",out var ambiguous);
            Check(!ambiguous && actual?.Endpoint==path.Substring(9),"running server IP and port: "+actual?.Endpoint);
            Console.WriteLine("PASS running SRCDS discovery "+actual.Endpoint);
            return;
        }
        if(Directory.Exists(path)) { Check(Game.Compatible(path),"installed fingerprint"); Console.WriteLine("PASS installed x64 client"); return; }
        if(path.EndsWith(".bin")) {
            using var file=File.OpenRead(path);
            var feed=new Feed(1234567); var batch=feed.Poll(file,out var reset);
            var a=new Analyzer(); foreach(var t in batch) a.Add(t);
            Check(reset && batch.Count==2 && a.Latest.Jumps==1 && a.Latest.Speed==500 && a.Latest.Delta==2 && a.Latest.State==Sync.Synced,"SRCDS");
            Console.WriteLine("PASS SourcePawn fixture through feed on "+feed.Map);
            return;
        }
        var engine=new Analyzer();
        int n=0,jumps=0,switches=0;
        foreach(var t in Shavit.Load(path,_=>{},100,800)) {
            var s=engine.Add(t);
            if(s==null) throw new Exception("Replay rejected");
            if(s.Takeoff) jumps++;
            if(s.Latency.HasValue) switches++;
            n++;
        }
        Check(n>0 && switches>0 && jumps>0,"real telemetry");
        Console.WriteLine($"PASS shavit {n} samples, {jumps} takeoffs, {switches} switches, {1/engine.Latest.Tick.Interval} Hz");
    }
    [STAThread]
    static int Main(string[] args) {
        try {
            var tmp=Directory.CreateDirectory(Path.Combine("artifacts","tests",Guid.NewGuid().ToString("N"))).FullName;
            Local.Root=tmp; Movement(); BatchedCommands(); Transport(tmp); Persistence(tmp); Layout(tmp); Visuals(Environment.GetEnvironmentVariable("SAL_PREVIEW"));
            foreach(var path in args) Extra(path);
            Console.WriteLine("PASS "+checks+" checks"); return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;
using static System.Math;

namespace StrafeAnalyzer.Launcher;

internal enum Widget { Graph, Sync, Route, Info, Menu }

internal sealed class Dashboard : IDisposable {
    readonly Settings cfg;
    internal Settings Config=>cfg;
    internal readonly Rectangle[] Bounds=new Rectangle[(int)Widget.Menu];
    public Analyzer Engine;
    Sample[] reference=Array.Empty<Sample>();
    int firstTakeoff;
    public Sample[] Reference {
        get=>reference;
        set { reference=value; firstTakeoff=Array.FindIndex(value,s=>s.Takeoff); }
    }
    public string Map="", ReferenceMap="";
    public bool Recording, Replay, Estimated, Paused;
    readonly Font font=new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel);
    readonly Font bold=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel);
    readonly Font reading=new Font("Segoe UI",20,FontStyle.Bold,GraphicsUnit.Pixel);
    static readonly Color Bg=Color.FromArgb(11,17,26), Grid=Color.FromArgb(42,57,76);
    static readonly Color Text=Color.FromArgb(219,232,248), Dim=Color.FromArgb(155,176,203);
    Graphics g;
    Graphics canvas;
    readonly Bitmap[] images=new Bitmap[4];
    internal Action<Widget,Bitmap,Rectangle,int> Present;
    Widget active;
    Size size;
    public Dashboard(Settings settings) { cfg=settings; Reset(); }
    public void Reset() { Engine=new Analyzer(2048,32,cfg.LossTolerance,cfg.Smooth); Paused=false; }
    public void Dispose() { font.Dispose(); bold.Dispose(); reading.Dispose(); foreach(var image in images) image?.Dispose(); }
    void Box(Color c,int x,int y,int w,int h) {
        using var brush=new SolidBrush(c);
        g.FillRectangle(brush,x,y,w,h);
    }
    void Label(string s,int x,int y,Color c,bool heading=false) {
        using var brush=new SolidBrush(c);
        g.DrawString(s,heading?bold:font,brush,x,y);
    }
    void Line(Color c,int x,int y,int u,int v,int width=1) {
        using var pen=new Pen(c,width);
        g.DrawLine(pen,x,y,u,v);
    }
    internal static Point Fit(Size area,Size panel,int x,int y) =>
        new Point(Max(0,Min(area.Width-panel.Width,x)),Max(0,Min(area.Height-panel.Height,y)));
    internal static Point Center(Size area,Size panel,double x,double y) =>
        Fit(area,panel,(int)Round(area.Width*x/100)-panel.Width/2,(int)Round(area.Height*y/100)-panel.Height/2);
    Point Place(Widget id,double x,double y,int w,int h) {
        active=id;
        int i=(int)id;
        double scale=Min(cfg.ScaleFor(id)/100.0,Min((double)size.Width/w,(double)size.Height/h));
        var panel=new Size(Max(1,(int)Round(w*scale)),Max(1,(int)Round(h*scale)));
        var p=Center(size,panel,x,y);
        Bounds[i]=new Rectangle(p,panel);
        if(images[i]?.Size!=panel) {
            images[i]?.Dispose();
            images[i]=new Bitmap(panel.Width,panel.Height,PixelFormat.Format32bppPArgb);
        }
        g=Graphics.FromImage(images[i]);
        g.Clear(Bg);
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform((float)panel.Width/w,(float)panel.Height/h);
        return Point.Empty;
    }
    void Composite() {
        g.Dispose(); g=null;
        var image=images[(int)active];
        var box=Bounds[(int)active];
        int opacity=cfg.OpacityFor(active);
        if(Present!=null && opacity<100) { Present(active,image,box,opacity); return; }
        if(opacity==100) { canvas.DrawImageUnscaled(image,box.Location); return; }
        using var attributes=new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix { Matrix33=opacity/100f });
        canvas.DrawImage(image,box,0,0,image.Width,image.Height,GraphicsUnit.Pixel,attributes);
    }
    internal Widget? Hit(Point point) {
        for(int i=Bounds.Length-1;i>=0;i--) if(Bounds[i].Contains(point)) return (Widget)i;
        return null;
    }
    internal void Move(Widget id,Rectangle panel,Size area) {
        if(area.Width<1 || area.Height<1) return;
        var p=Fit(area,panel.Size,panel.X,panel.Y);
        double x=Round(100.0*(p.X+panel.Width/2)/area.Width,3);
        double y=Round(100.0*(p.Y+panel.Height/2)/area.Height,3);
        switch(id) {
            case Widget.Graph: cfg.Centered=false; cfg.GraphX=x; cfg.GraphY=y; break;
            case Widget.Sync: cfg.SyncX=x; cfg.SyncY=y; break;
            case Widget.Route: cfg.RouteX=x; cfg.RouteY=y; break;
            case Widget.Info: cfg.InfoX=x; cfg.InfoY=y; break;
            case Widget.Menu: cfg.MenuX=x; cfg.MenuY=Round(100.0*p.Y/area.Height,3); break;
        }
    }
    Color State(Sample s) => s.Lost ? cfg.Lost : s.State==Sync.Counter ? cfg.Counter : s.State==Sync.Synced ? cfg.Synced : cfg.Missed;
    Color Side(Direction d) => d==Direction.Left ? cfg.Left : d==Direction.Right ? cfg.Right : Grid;
    public void Render(Graphics graphics,Size viewport,bool editing=false) {
        Array.Clear(Bounds,0,Bounds.Length);
        if(Engine.Latest==null || viewport.Width<400 || viewport.Height<300) return;
        canvas=graphics; size=viewport;
        var last=Engine.Latest;
        var window=Engine.History.Last(512);
        if(cfg.StrafeTrainer || cfg.ScrollGraph || cfg.VelocityGraph || cfg.DirectionGraph) { Graphs(); Composite(); }
        if(cfg.SyncTrainer) { SyncList(); Composite(); }
        if(cfg.Route) { Route(last,window); Composite(); }
        Info(last,window); Composite();
        if(editing) {
            using var pen=new Pen(Color.FromArgb(86,193,201)) { DashStyle=DashStyle.Dash };
            foreach(var r in Bounds) if(!r.IsEmpty) graphics.DrawRectangle(pen,r.X,r.Y,r.Width-1,r.Height-1);
        }
        canvas=null;
    }
    void Graphs() {
        var ticks=Engine.History.Last(Min(cfg.History,(size.Width-50)/cfg.DataWidth));
        int step=cfg.DataWidth, w=Max(370,step*ticks.Length), h=Min(180,20*cfg.DataHeight);
        int height=34+(cfg.StrafeTrainer?h+28:0)+(cfg.VelocityGraph?64:0)+(cfg.ScrollGraph?16:0)+(cfg.DirectionGraph?16:0);
        var p=Place(Widget.Graph,cfg.Centered?50:cfg.GraphX,cfg.GraphY,w+24,height);
        int x=p.X+12, y=p.Y+6;
        Box(Bg,p.X,p.Y,w+24,height);
        var last=ticks[ticks.Length-1];
        Label($"{last.Speed:0.0} u/s",x,y,Text,true);
        y+=25;
        if(cfg.StrafeTrainer) {
            var turn=last.Delta>0?"Left":last.Delta<0?"Right":"Turn";
            bool target=last.Speed>0 && last.Ideal>0;
            string ideal=target?$"{last.Ideal:0.00}°":"—";
            double diff=Round(Abs(last.Delta)-last.Ideal,2);
            string correction=!target?"":diff==0?"On target":$"{(diff<0?"Add":"Reduce by")} {Abs(diff):0.00}°";
            Label($"{turn}  {Abs(last.Delta):0.00}°",x+127,y-25,Text,true);
            if(target) {
                Label($"Target  {ideal}",x,y,Dim);
                Label(correction,x+127,y,cfg.Synced);
            }
            y+=22;
            if(cfg.Style==GraphStyle.Horizontal || cfg.Style==GraphStyle.Vertical) {
                bool horiz=cfg.Style==GraphStyle.Horizontal;
                double ratio=last.Ideal>0 ? Min(2,last.DisplayYaw/last.Ideal) : 0;
                if(cfg.Invert) ratio=2-ratio;
                if(horiz) {
                    Box(Grid,x,y+h/2-5,w,10);
                    Box(State(last),x,y+h/2-5,(int)(w*ratio/2),10);
                    Line(cfg.Ideal,x+w/2,y,x+w/2,y+h,2);
                } else {
                    Box(Grid,x+w/2-6,y,12,h);
                    int n=(int)(h*ratio/2);
                    Box(State(last),x+w/2-6,y+h-n,12,n);
                    Line(cfg.Ideal,x+w/2-30,y+h/2,x+w/2+30,y+h/2,2);
                }
            } else {
                // Use discrete limits so small changes don't resize the trace on every frame.
                double limit=20;
                if(cfg.AutoScale) {
                    double peak=ticks.Max(s=>Max(s.DisplayYaw,s.Ideal));
                    limit=peak<=2 ? 2 : peak<=4 ? 4 : peak<=8 ? 8 : peak<=12 ? 12 : 20;
                    if(cfg.Details) Label($"0–{limit}°",x+w-52,y-22,Dim);
                }
                int Y(double angle) => y+(int)Round(Min(limit,angle)*h/limit)*(cfg.Invert?1:-1)+(cfg.Invert?0:h);
                Line(Grid,x,y+h/2,x+w,y+h/2);
                for(int i=0;i<ticks.Length;i++) {
                    int u=x+i*step;
                    var s=ticks[i];
                    int a=Y(s.DisplayYaw);
                    if(cfg.Style==GraphStyle.Filled) Box(State(s),u,Min(a,Y(0)),step,Abs(a-Y(0)));
                    else if(i>0) Line(State(s),u-step,Y(ticks[i-1].DisplayYaw),u,a,cfg.LineSize);
                    if(i>0) Line(cfg.Ideal,u-step,Y(ticks[i-1].Ideal),u,Y(s.Ideal),cfg.LineSize);
                }
            }
            y+=h+6;
        }
        if(cfg.VelocityGraph) {
            Line(Grid,x,y+58,x+w,y+58);
            bool compare=Reference.Length>1 && ReferenceMap==Map && !Replay;
            int first=firstTakeoff;
            var takeoff=compare ? Engine.History.Last(2048).FirstOrDefault(s=>s.Takeoff && s.Jumps==1) : null;
            int Index(Sample s) => takeoff==null || first<0 ? -1 :
                first+(int)Round((s.Tick.Command-takeoff.Tick.Command)*s.Tick.Interval/Reference[first].Tick.Interval);
            double low=ticks.Min(s=>s.Speed), peak=ticks.Max(s=>s.Speed);
            if(compare) foreach(var t in ticks) {
                int j=Index(t);
                if(j>=0 && j<Reference.Length) {
                    low=Min(low,Reference[j].Speed);
                    peak=Max(peak,Reference[j].Speed);
                }
            }
            if(cfg.AutoScale) {
                low=Max(0,Floor((low-5)/50)*50);
                peak=Max(low+100,Ceiling((peak+5)/50)*50);
            } else {
                low=0;
                peak=Max(350,peak);
            }
            int Y(double speed)=>y+58-(int)Round(54*(speed-low)/(peak-low));
            for(int i=1;i<ticks.Length;i++) {
                int u=x+i*step;
                Line(ticks[i].Lost?cfg.Lost:cfg.Synced,u-step,Y(ticks[i-1].Speed),u,Y(ticks[i].Speed),cfg.LineSize);
                if(!compare) continue;
                int a=Index(ticks[i-1]), b=Index(ticks[i]);
                if(a>=0 && b>=0 && a<Reference.Length && b<Reference.Length)
                    Line(cfg.Ideal,u-step,Y(Reference[a].Speed),u,Y(Reference[b].Speed));
            }
            y+=64;
        }
        for(int i=0;i<ticks.Length;i++) {
            var s=ticks[i]; int u=x+i*step;
            if(cfg.ScrollGraph) {
                Box(s.Tick.Ground?cfg.Ideal:Grid,u,y,step,5);
                Box(s.Tick.Jump?cfg.Missed:Grid,u,y+6,step,5);
            }
            if(cfg.DirectionGraph) {
                int v=y+(cfg.ScrollGraph?16:0);
                Box(Side(s.Mouse),u,v,step,5);
                Box(s.State==Sync.Counter?cfg.Counter:Side(Analyzer.Side(s.Key)),u,v+6,step,5);
            }
        }
    }
    internal static Color OffsetColor(int ticks)=>ticks switch {
        <= -4 or >= 3 => Color.FromArgb(255,87,92),
        -3 or 1 or 2 => Color.FromArgb(255,218,49),
        -2 => Color.FromArgb(83,202,255),
        -1 => Color.White,
        0 => Color.FromArgb(72,235,128)
    };
    void SyncList() {
        var list=Engine.Switches.Last(cfg.SwitchHistory);
        int h=40+list.Length*21;
        var p=Place(Widget.Sync,cfg.SyncX,cfg.SyncY,246,h);
        Box(Bg,p.X,p.Y,246,h);
        Label("Sync Trainer",p.X+12,p.Y+8,Text,true);
        if(list.Length>0) Label($"{list.Count(s=>s.Grade==Timing.Perfect)} of {list.Length}",p.X+176,p.Y+8,cfg.Synced,true);
        int y=p.Y+34;
        foreach(var s in list) {
            int n=s.Latency.Value;
            int error=SyncTiming.Error(n);
            string detail=error==0?"Perfect":$"{(error<0?"Early":"Late")}  {Abs(error)}";
            Label($"{(s.Strafe==Direction.Left?"←":"→")}   {s.Strafes}",p.X+12,y,Side(s.Strafe));
            Color color=OffsetColor(n);
            Box(Color.FromArgb(color.R/5,color.G/5,color.B/5),p.X+75,y,52,20);
            using var brush=new SolidBrush(color);
            using var format=new StringFormat { Alignment=StringAlignment.Center };
            g.DrawString($"{n:+0;-0;0}",bold,brush,new PointF(p.X+101,y-1),format);
            Label(detail,p.X+143,y,error==0?Color.White:Dim);
            y+=21;
        }
    }
    // Halfway around the arc is the target, independent of speed and turn direction.
    internal static float Sweep(double angle,double target)=>
        target<=0 ? 0 : (float)Max(0,Min(270,135*angle/target));
    void TurnGauge(int x,int y,(Direction side,double angle,double ideal)? turn) {
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int cx=x+61, cy=y+65;
        var arc=new Rectangle(cx-51,cy-51,102,102);
        using var track=new Pen(Color.FromArgb(49,67,88),10);
        g.DrawArc(track,arc,135,270);
        bool ready=turn.HasValue && turn.Value.ideal>0;
        var data=turn.GetValueOrDefault();
        var delta=Round(data.angle,1)-Round(data.ideal,1);
        var cyan=Color.FromArgb(85,219,245);
        var amber=Color.FromArgb(255,193,78);
        if(ready) {
            float sweep=Sweep(data.angle,data.ideal);
            using var fill=new Pen(cyan,10);
            if(sweep>0) g.DrawArc(fill,arc,135,Min(135,sweep));
            if(sweep>135) {
                using var over=new Pen(amber,10);
                g.DrawArc(over,arc,270,sweep-135);
            }
        }
        Line(Color.White,cx,cy-62,cx,cy-40,4);
        using var center=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center };
        g.DrawString(ready?$"{data.angle:0.0}°":"—",reading,Brushes.White,new PointF(cx,cy-4),center);
        g.DrawString(ready?(data.side==Direction.Left?"LEFT":"RIGHT"):"",font,Brushes.LightSteelBlue,new PointF(cx,cy+18),center);
        int u=x+135;
        Label("Last strafe",u,y+12,Text,true);
        if(ready) {
            Label($"Target  {data.ideal:0.0}°",u,y+40,Color.White);
            Label(delta==0?"On target":delta<0?"Turn more":"Turn less",u,y+67,delta>0?amber:cyan,true);
            if(delta!=0) Label($"{Abs(delta):0.0}°",u,y+88,delta>0?amber:cyan,true);
        } else {
            Label("Switch twice",u,y+43,Dim);
            Label("in the air",u,y+64,Dim);
        }
        g.Restore(state);
    }
    void Info(Sample s,Sample[] window) {
        Tick t=s.Tick;
        bool compass=cfg.Details && (cfg.MovementVectors||cfg.DeadZones);
        bool low=cfg.FpsCheck && t.FpsMax>0 && t.FpsMax+0.01<1/t.Interval;
        bool extra=cfg.Details;
        var turn=s.CompletedTurn;
        int height=40+(cfg.ShowKeys?25:0)+(cfg.CoachingStats&&extra?60:0)+(low?20:0)+(cfg.JumpEstimate&&extra?20:0)+(compass?112:0)
            +(cfg.Tempo?20:0)+(cfg.ShowAngles?122:0)+(extra?20:0)+(Recording||Replay||Paused?21:0);
        var p=Place(Widget.Info,cfg.InfoX,cfg.InfoY,282,height);
        Box(Bg,p.X,p.Y,282,height);
        int x=p.X+12,y=p.Y+8;
        if(Recording||Replay||Paused) {
            Label(Recording?"●  Recording":Paused?"Paused":"Replay",x,y,Recording?cfg.Lost:Dim); y+=21;
        }
        Label($"Jumps   {s.Jumps}",x,y,Text,true);
        Label($"Strafes   {s.Strafes}",x+132,y,Text,true);
        y+=25;
        if(cfg.ShowKeys) {
            int u=x;
            foreach(var pair in new[]{(Buttons.Forward,"W"),(Buttons.Left,"A"),(Buttons.Back,"S"),(Buttons.Right,"D"),(Buttons.Jump,"Space"),(Buttons.Duck,"Ctrl")}) {
                Label(pair.Item2,u,y,(t.Keys&pair.Item1)!=0?cfg.Synced:Dim); u+=pair.Item2.Length*9+13;
            }
            if(s.Mouse!=Direction.None) Label(s.Mouse==Direction.Left?"←":"→",u,y,Side(s.Mouse));
            y+=25;
        }
        if(cfg.ShowAngles) {
            TurnGauge(x,y,turn);
            y+=122;
        }
        if(cfg.CoachingStats && extra) {
            double? ratio=Coaching.Sensitivity(window);
            var rise=window.LastOrDefault(a=>a.RiseTicks.HasValue);
            double? range=Coaching.Range(window,cfg.TargetStrafes);
            Label("Sensitivity   "+(ratio.HasValue?$"× {ratio:0.00}":"—"),x,y,Text);
            Label($"Angle for {cfg.TargetStrafes} strafes   "+(range.HasValue?$"{range:0.0}°":"—"),x,y+20,Text);
            Label("Time to 80%   "+(rise==null?"—":$"{rise.RiseTicks} ticks"),x,y+40,Text);
            y+=60;
        }
        if(low) { Label($"Low frame cap · {t.FpsMax} FPS",x,y,cfg.Lost); y+=20; }
        if(cfg.Tempo) {
            double? tempo=Coaching.Tempo(Engine.Switches.Last(cfg.SwitchHistory));
            Label("Switches per second   "+(tempo.HasValue?$"{tempo:0.00}":"—"),x,y,Text); y+=20;
        }
        if(extra) {
            Label($"Yaw {t.Yaw:0}°   Pitch {t.Pitch:0}°   Roll {t.Roll:0}°",x,y,Dim); y+=20;
        }
        if(cfg.JumpEstimate && extra) {
            var launch=window.LastOrDefault(a=>a.Takeoff);
            double? d=launch==null?null:Coaching.FlightDistance(s,launch.Tick.Z);
            Label("Distance to landing   "+(d.HasValue?$"≈ {d:0} units":"—"),x,y,Dim); y+=20;
        }
        if(!compass) return;
        int cx=x+58,cy=y+54;
        double velocity=Coaching.VelocityYaw(t);
        using var outline=new Pen(Grid);
        g.DrawEllipse(outline,cx-47,cy-47,94,94);
        if(cfg.DeadZones && s.Speed>30) {
            double half=Coaching.DeadHalfAngle(s.Speed);
            using var brush=new SolidBrush(Color.FromArgb(80,40,47));
            g.FillPie(brush,cx-46,cy-46,92,92,(float)(t.Yaw-velocity-90-half),(float)(2*half));
        }
        void Vector(double degrees,Color color,int len) {
            double a=degrees*PI/180;
            Line(color,cx,cy,cx-(int)(Sin(a)*len),cy-(int)(Cos(a)*len),2);
        }
        if(cfg.MovementVectors) {
            Vector(0,cfg.Ideal,46);
            if(t.ForwardMove!=0 || t.SideMove!=0) Vector(Coaching.WishYaw(t)-t.Yaw,cfg.Missed,40);
        }
        if(s.Speed>0) Vector(velocity-t.Yaw,cfg.Synced,44);
        if(cfg.MovementVectors) {
            Label("View",x+125,y+12,cfg.Ideal);
            Label("Keys",x+125,y+52,cfg.Missed);
        }
        Label("Movement",x+125,y+32,cfg.Synced);
        if(cfg.DeadZones) Label("Dead zone",x+125,y+72,cfg.Lost);
    }
    void Route(Sample s,Sample[] history) {
        var p=Place(Widget.Route,cfg.RouteX,cfg.RouteY,212,208);
        Box(Bg,p.X,p.Y,212,208);
        bool reference=Reference.Length>1 && ReferenceMap==Map && !Replay;
        Label(reference?"Reference":"Route",p.X+12,p.Y+8,Text,true);
        int x=p.X+106,y=p.Y+113;
        double scale=85.0/cfg.DrawDistance;
        var source=reference ? Reference : history;
        var state=g.Save();
        g.SetClip(new Rectangle(p.X+8,p.Y+28,196,172),CombineMode.Intersect);
        Line(Grid,x-90,y,x+90,y); Line(Grid,x,y-85,x,y+85);
        for(int i=1;i<source.Length;i++) {
            var a=source[i-1].Tick; var b=source[i].Tick;
            double dx=b.X-s.Tick.X,dy=b.Y-s.Tick.Y,dz=b.Z-s.Tick.Z;
            if(dx*dx+dy*dy+dz*dz>cfg.DrawDistance*cfg.DrawDistance || source[i].Break ||
                Abs(a.X-b.X)+Abs(a.Y-b.Y)>256) continue;
            Color color=b.Ground?cfg.PathGround:b.Crouched||b.Duck?cfg.PathDuck:cfg.RouteLoss&&source[i].Lost?cfg.Lost:cfg.PathAir;
            int u=x+(int)(dx*scale),v=y-(int)(dy*scale);
            if(cfg.PathStyle==PathStyle.Line) Line(color,x+(int)((a.X-s.Tick.X)*scale),y-(int)((a.Y-s.Tick.Y)*scale),u,v,cfg.PathWidth);
            else Box(color,u,v,cfg.PathWidth,cfg.PathWidth);
        }
        Box(Text,x-2,y-2,5,5);
        g.Restore(state);
    }
}

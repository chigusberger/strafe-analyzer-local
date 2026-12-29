using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Linq;
using static System.Math;

namespace StrafeAnalyzer.Launcher;

// Color-key transparency cannot blend with the game. Use a constant-alpha
// window for each translucent panel, without accepting focus or clicks.
internal sealed class PanelLayer : Form {
    Bitmap frame;
    internal bool Used;
    internal PanelLayer() {
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        TopMost=true; ShowInTaskbar=false; DoubleBuffered=true;
    }
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {
        get { var cp=base.CreateParams; cp.ExStyle|=0x80000|0x80|0x20|0x08000000; return cp; }
    }
    internal void Present(Bitmap image,Rectangle rect,int alpha) {
        Used=true; frame=image;
        if(Bounds!=rect) Bounds=rect;
        if(Opacity!=alpha/100.0) Opacity=alpha/100.0;
        if(!Visible) Show();
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)=>e.Graphics.DrawImageUnscaled(frame,Point.Empty);
}

// The editor is a child control of the HUD or replay surface. No game window changes.
internal sealed class Hud : Form {
    readonly Dashboard view;
    readonly LayoutEditor editor;
    readonly Action finish;
    readonly PanelLayer[] layers=new PanelLayer[4];
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
    const int InsertId=71, HotkeyMessage=0x312;
    public bool InsertRegistered {get; private set;}
    public event Action InsertPressed;
    public bool Editing { get; private set; }
    public Hud(Dashboard dashboard,Action save,Action close) {
        view=dashboard; finish=close;
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        TopMost=true;
        DoubleBuffered=true;
        BackColor=TransparencyKey=Color.Fuchsia;
        editor=new LayoutEditor(this,view,()=>ClientSize,save,close);
    }
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {
        get {
            var cp=base.CreateParams;
            cp.ExStyle|=0x80000; // layered
            // Expose an accessible window only while the user is arranging panels.
            if(!Editing) cp.ExStyle=(cp.ExStyle & ~0x40000)|0x80|0x20|0x08000000;
            return cp;
        }
    }
    // Only while the training surface is visible. Keep polling as a fallback if already bound.
    void ReleaseKey() {
        if(InsertRegistered) UnregisterHotKey(Handle,InsertId);
        InsertRegistered=false;
    }
    protected override void OnVisibleChanged(EventArgs e) {
        base.OnVisibleChanged(e);
        if(Visible && !InsertRegistered) InsertRegistered=RegisterHotKey(Handle,InsertId,0x4000,(uint)Keys.Insert);
        else if(!Visible) {
            ReleaseKey();
            foreach(var layer in layers) layer?.Hide();
        }
    }
    protected override void OnHandleDestroyed(EventArgs e) {
        ReleaseKey();
        base.OnHandleDestroyed(e);
    }
    protected override void WndProc(ref Message m) {
        if(m.Msg==HotkeyMessage && m.WParam.ToInt32()==InsertId && InsertRegistered) {
            InsertPressed?.Invoke();
            return;
        }
        base.WndProc(ref m);
    }
    public void Edit(bool open) {
        if(Editing==open) return;
        Editing=open;
        Text=open?"Strafe Analyzer panels":"";
        UpdateStyles();
        editor.SetOpen(open);
        if(open && Visible) Activate();
        Local.Log(open ? "HUD editor opened" : "HUD editor closed");
        Invalidate();
    }
    void DrawLayer(Widget id,Bitmap image,Rectangle rect,int alpha) {
        if(Editing) {
            // Keep the entire panel hit-testable while dragging, with a neutral preview background.
            using var brush=new SolidBrush(Color.FromArgb(86,98,110));
            preview.FillRectangle(brush,rect);
            using var attr=new System.Drawing.Imaging.ImageAttributes();
            attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33=alpha/100f });
            preview.DrawImage(image,rect,0,0,image.Width,image.Height,GraphicsUnit.Pixel,attr);
            return;
        }
        rect.Offset(Location);
        (layers[(int)id]??=new PanelLayer()).Present(image,rect,alpha);
    }
    Graphics preview;
    protected override void OnPaint(PaintEventArgs e) {
        foreach(var layer in layers) if(layer!=null) layer.Used=false;
        preview=e.Graphics;
        view.Present=DrawLayer;
        try { view.Render(e.Graphics,ClientSize,Editing); }
        finally {
            view.Present=null; preview=null;
            foreach(var layer in layers) if(layer!=null && !layer.Used && layer.Visible) layer.Hide();
        }
    }
    protected override void Dispose(bool disposing) {
        if(disposing) foreach(var layer in layers) layer?.Dispose();
        base.Dispose(disposing);
    }
    protected override void OnFormClosing(FormClosingEventArgs e) {
        if(e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; finish(); }
        base.OnFormClosing(e);
    }
}

internal sealed class LayoutEditor : Panel {
    readonly Form surface;
    readonly Dashboard view;
    readonly Func<Size> area;
    readonly Action save;
    readonly Panel pages=new Panel();
    readonly Button[] tabs=new Button[6];
    int current;
    readonly Label title;
    readonly Button fold;
    Widget? moving;
    Point grab;
    bool collapsed;
    const int Bar=42, MenuWidth=444;
    static readonly Color Ink=Color.FromArgb(11,17,26), Paper=Color.FromArgb(220,232,248),
        Accent=Color.FromArgb(86,193,201), Rail=Color.FromArgb(29,45,63);

    bool CanMoveHud=>surface is Hud || surface is Playback;
    public LayoutEditor(Form owner,Dashboard dashboard,Func<Size> viewport,Action persist,Action close) {
        Visible=false;
        surface=owner; view=dashboard; area=viewport; save=persist;
        Font=new Font("Segoe UI",13,GraphicsUnit.Pixel);
        BackColor=Rail;
        title=new Label {Text="    Settings",TextAlign=ContentAlignment.MiddleLeft,
            Font=new Font("Segoe UI",16,FontStyle.Bold,GraphicsUnit.Pixel),
            ForeColor=Paper,Cursor=Cursors.SizeAll,Bounds=new Rectangle(0,0,161,Bar)};
        Controls.Add(title);
        Button ActionButton(string text,int x,int width,Action action) {
            var b=new Button {Text=text,FlatStyle=FlatStyle.Flat,ForeColor=Accent,BackColor=Ink,
                Bounds=new Rectangle(x,5,width,Bar-10),Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;
            b.Click+=(_,_)=>action();
            Controls.Add(b);
            return b;
        }
        ActionButton("Reset positions",161,146,()=> {
            view.Config.ResetLayout(); Arrange(); SaveLayout();
        });
        fold=ActionButton("−",311,35,ToggleSize);
        var done=ActionButton("Done",350,88,close);
        done.ForeColor=Ink; done.BackColor=Accent;
        var names=new[]{"Panels","Graphs","Position","Route","Colors","Appearance"};
        for(int i=0;i<tabs.Length;i++) {
            int index=i;
            var tab=ActionButton(names[i],2+i*68,i==5?100:68,()=>Page(index));
            tab.Top=Bar; tabs[i]=tab;
        }
        pages.BackColor=Ink; pages.AutoScroll=true;
        Controls.Add(pages);
        foreach(Control c in Controls) if(c!=pages) c.Tag=c.Bounds;
        surface.Controls.Add(this);
        surface.Resize+=(_,_)=>{ if(Visible) Arrange(); };
        surface.MouseDown+=(_,e)=>{ if(Visible && CanMoveHud && e.Button==MouseButtons.Left) BeginMove(view.Hit(e.Location),e.Location); };
        title.MouseDown+=(_,e)=>{ if(e.Button==MouseButtons.Left) BeginMove(Widget.Menu,new Point(Left+e.X,Top+e.Y)); };
        surface.MouseMove+=(_,e)=> {
            if(!Visible) return;
            surface.Cursor=moving.HasValue || CanMoveHud && view.Hit(e.Location).HasValue ? Cursors.SizeAll : Cursors.Default;
            if(!moving.HasValue) return;
            var id=moving.Value;
            var box=id==Widget.Menu?Bounds:view.Bounds[(int)id];
            box.Location=new Point(e.X-grab.X,e.Y-grab.Y);
            view.Move(id,box,area());
            if(id==Widget.Menu) Arrange();
            surface.Invalidate();
        };
        surface.MouseUp+=(_,e)=>{ if(e.Button==MouseButtons.Left) EndMove(); };
        surface.MouseCaptureChanged+=(_,_)=>{ if(!surface.Capture) EndMove(); };
    }
    void Page(int index) {
        current=index;
        for(int i=0;i<tabs.Length;i++) {
            tabs[i].BackColor=i==index?Ink:Rail;
            tabs[i].ForeColor=i==index?Accent:Paper;
        }
        pages.SuspendLayout();
        try {
            while(pages.Controls.Count>0) pages.Controls[0].Dispose();
            pages.AutoScrollPosition=Point.Empty;
            var settings=view.Config;
            var fields=TypeDescriptor.GetProperties(settings).Cast<PropertyDescriptor>()
                .Where(p=>p.IsBrowsable && p.Category.StartsWith((index+1)+" "))
                .OrderBy(p=>IsDetail(p.Name)).ToArray();
            for(int i=0;i<fields.Length;i++) {
                var field=fields[i];
                var value=field.GetValue(settings);
                int x=10+i%2*211, y=8+i/2*(index==0?40:48);
                string caption=field.DisplayName;
                void Change(object updated) {
                    field.SetValue(settings,updated);
                    if(index==5) Arrange();
                    if(!view.Replay && field.Name is ("LossTolerance" or "Smooth")) view.Reset();
                    save(); surface.Invalidate();
                }
                if(value is bool flag) {
                    var check=new CheckBox { Name=field.Name,Text=" "+caption,Checked=flag,ForeColor=flag?Paper:Color.LightSlateGray,
                        Bounds=new Rectangle(x+6,y+(index==0?0:8),201,34),Cursor=Cursors.Hand };
                    if(IsDetail(field.Name)) check.Visible=settings.Details;
                    check.CheckedChanged+=(_,_)=> {
                        check.ForeColor=check.Checked?Paper:Color.LightSlateGray;
                        Change(check.Checked);
                        if(field.Name=="Details") {
                            foreach(CheckBox item in pages.Controls.OfType<CheckBox>())
                                if(IsDetail(item.Name)) item.Visible=settings.Details;
                        }
                    };
                    pages.Controls.Add(check);
                    continue;
                }
                if(value is Color color) {
                    var swatch=new Button {BackColor=color,AccessibleName=caption,Cursor=Cursors.Hand,
                        FlatStyle=FlatStyle.Flat,Bounds=new Rectangle(x+4,y+11,26,22)};
                    swatch.FlatAppearance.BorderSize=0;
                    swatch.Click+=(_,_)=> {
                        using var dialog=new ColorDialog {Color=swatch.BackColor,FullOpen=true};
                        if(dialog.ShowDialog(surface)==DialogResult.OK) {
                            swatch.BackColor=dialog.Color;
                            Change(dialog.Color);
                        }
                    };
                    pages.Controls.Add(swatch);
                    pages.Controls.Add(new Label { Text=caption,ForeColor=Paper,Bounds=new Rectangle(x+40,y+12,168,24) });
                    continue;
                }
                pages.Controls.Add(new Label {Text=caption,ForeColor=Paper,Bounds=new Rectangle(x+2,y,200,20)});
                if(value is Enum choice) {
                    var combo=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
                        AccessibleName=caption,BackColor=Rail,ForeColor=Paper,Bounds=new Rectangle(x,y+20,199,24)};
                    var values=Enum.GetValues(field.PropertyType);
                    foreach(var option in values) combo.Items.Add(option switch {
                        GraphStyle.Filled=>"Bars", GraphStyle.Line=>"Line", GraphStyle.Horizontal=>"Horizontal",
                        GraphStyle.Vertical=>"Vertical", PathStyle.Line=>"Line", PathStyle.Dots=>"Dots",_=>option.ToString()
                    });
                    combo.SelectedIndex=Array.IndexOf(values,choice);
                    combo.SelectionChangeCommitted+=(_,_)=>Change(values.GetValue(combo.SelectedIndex));
                    pages.Controls.Add(combo);
                    continue;
                }
                int max=field.Name switch {
                    "History"=>500, "TargetStrafes"=>50,"DataHeight"=>40, "SwitchHistory" or "DataWidth"=>15,
                    "LineSize" or "PathWidth"=>10, "DrawDistance"=>10000,"LossTolerance"=>1000,
                    "ReplayAirAccel" or "ReplayGravity"=>100000, _=>100
                };
                int min=field.Name=="History"?4:value is int?1:0;
                if(index==5) {
                    bool menu=field.Name.StartsWith("Menu");
                    bool scale=field.Name.EndsWith("Scale");
                    min=scale?(menu?85:50):(menu?50:10);
                    max=scale?(menu?130:200):100;
                }
                var number=new NumericUpDown {AccessibleName=caption,Bounds=new Rectangle(x,y+20,199,24),
                    BackColor=Rail,ForeColor=Paper,BorderStyle=BorderStyle.FixedSingle,
                    Minimum=min,Maximum=max,DecimalPlaces=value is int?0:index==2?3:2,
                    Increment=index==5?5:field.Name=="LossTolerance"?0.01m:1, Value=Convert.ToDecimal(value)};
                number.ValueChanged+=(_,_)=>Change(Convert.ChangeType(number.Value,field.PropertyType));
                pages.Controls.Add(number);
            }
            foreach(Control c in pages.Controls) c.Tag=c.Bounds;
            Arrange();
        } finally { pages.ResumeLayout(); }
    }
    static bool IsDetail(string name)=>name is "CoachingStats" or "JumpEstimate" or "MovementVectors" or "DeadZones";
    void ToggleSize() {
        collapsed=!collapsed;
        fold.Text=collapsed?"+":"−";
        Arrange();
    }
    void SaveLayout() {
        save(); if(current==2) Page(current); surface.Invalidate();
    }
    void BeginMove(Widget? id,Point cursor) {
        if(!id.HasValue) return;
        var box=id==Widget.Menu?Bounds:view.Bounds[(int)id.Value];
        grab=new Point(cursor.X-box.X,cursor.Y-box.Y);
        moving=id;
        surface.Capture=true;
    }
    void EndMove() {
        if(!moving.HasValue) return;
        Local.Log("HUD drag • "+moving.Value);
        moving=null;
        surface.Capture=false;
        surface.Cursor=Cursors.Default;
        SaveLayout();
    }
    void Arrange() {
        var viewport=area();
        if(viewport.Width<=0 || viewport.Height<=0) return;
        double scale=Min(view.Config.MenuScale/100.0,Min(viewport.Width/(double)MenuWidth,(viewport.Height-8)/384.0));
        if(scale<=0) return;
        int S(int n)=>(int)Round(n*scale);
        var full=new Size(S(MenuWidth),S(384));
        if(full.Height<=0) return;
        var p=Dashboard.Fit(viewport,collapsed?new Size(full.Width,S(Bar)):full,
            (int)Round(viewport.Width*view.Config.MenuX/100)-full.Width/2,
            (int)Round(viewport.Height*view.Config.MenuY/100));
        Bounds=new Rectangle(p.X,p.Y,full.Width,collapsed?S(Bar):full.Height);
        if(surface is Hud hud && hud.Editing) hud.Opacity=view.Config.MenuOpacity/100.0;
        if(Font.Size!=S(13)) {
            var previous=Font; Font=new Font("Segoe UI",Max(1,S(13)),GraphicsUnit.Pixel); previous.Dispose();
        }
        foreach(var c in Controls.Cast<Control>().Concat(pages.Controls.Cast<Control>()))
            if(c.Tag is Rectangle r) c.Bounds=new Rectangle(S(r.X),S(r.Y),S(r.Width),S(r.Height));
        pages.Bounds=new Rectangle(1,S(Bar+32),Width-2,Max(1,Height-S(Bar+32)-1));
        pages.Visible=!collapsed;
    }
    public void SetOpen(bool open) {
        if(open) {
            collapsed=false; fold.Text="−";
            Arrange(); Page(current); Show(); BringToFront();
        } else {
            EndMove();
            if(surface is Hud hud) hud.Opacity=1;
            Hide(); surface.Cursor=Cursors.Default;
            save();
        }
        surface.Invalidate();
    }
}

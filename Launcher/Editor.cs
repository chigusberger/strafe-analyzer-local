using System;
using System.Drawing;
using System.Windows.Forms;
using static System.Math;

namespace StrafeAnalyzer.Launcher;

// The editor is a child control of the HUD or replay surface. No game window changes.
internal sealed class Hud : Form {
    readonly Dashboard view;
    readonly LayoutEditor editor;
    readonly Action finish;
    public bool Editing { get; private set; }
    public Hud(Dashboard dashboard,Action save,Action close) {
        view=dashboard; finish=close;
        FormBorderStyle=FormBorderStyle.None;
        ShowInTaskbar=false;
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
            cp.ExStyle|=0x80000|0x80; // layered tool window
            if(!Editing) cp.ExStyle|=0x20|0x08000000; // click through, no activation
            return cp;
        }
    }
    public void Edit(bool open) {
        if(Editing==open) return;
        Editing=open;
        UpdateStyles();
        editor.SetOpen(open);
        if(open && Visible) Activate();
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)=>view.Render(e.Graphics,ClientSize,Editing);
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
    readonly PropertyGrid grid;
    readonly Label title;
    readonly Button fold;
    Widget? moving;
    Point grab;
    bool collapsed;
    const int Bar=36;
    static readonly Color Ink=Color.FromArgb(11,17,26), Paper=Color.FromArgb(220,232,248),
        Accent=Color.FromArgb(86,193,201), Rail=Color.FromArgb(29,45,63);

    bool CanMoveHud=>surface is Hud || surface is Playback;
    public LayoutEditor(Form owner,Dashboard dashboard,Func<Size> viewport,Action persist,Action close) {
        Visible=false;
        surface=owner; view=dashboard; area=viewport; save=persist;
        Font=new Font("Segoe UI",13,GraphicsUnit.Pixel);
        BackColor=Rail;
        title=new Label {Text="  ⠿   Настройки HUD",TextAlign=ContentAlignment.MiddleLeft,
            ForeColor=Paper,Cursor=Cursors.SizeAll,Bounds=new Rectangle(0,0,157,Bar)};
        Controls.Add(title);
        Button ActionButton(string text,int x,int width,Action action) {
            var b=new Button {Text=text,FlatStyle=FlatStyle.Flat,ForeColor=Accent,BackColor=Ink,
                Bounds=new Rectangle(x,3,width,Bar-6),Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;
            b.Click+=(_,_)=>action();
            Controls.Add(b);
            return b;
        }
        ActionButton("Сброс позиций",157,122,()=> {
            view.Config.ResetLayout(); Arrange(); SaveLayout();
        });
        fold=ActionButton("−",282,33,ToggleSize);
        ActionButton("Готово",318,77,close);
        Controls.Add(new Label {Text=CanMoveHud?"ЛКМ · тяните панели за любую точку, меню за заголовок":"Перемещение панелей · Insert в игре или повторе",
            ForeColor=Paper,BackColor=Ink,Bounds=new Rectangle(1,Bar,397,31),TextAlign=ContentAlignment.MiddleCenter});
        grid=new PropertyGrid { SelectedObject=view.Config,ViewBackColor=Ink,ViewForeColor=Paper,
            LineColor=Rail,CategoryForeColor=Accent,ToolbarVisible=false,HelpVisible=false,
            SelectedItemWithFocusBackColor=Accent,SelectedItemWithFocusForeColor=Ink };
        grid.PropertyValueChanged+=(_,e)=> {
            if(!view.Replay && e.ChangedItem.PropertyDescriptor.Name is ("LossTolerance" or "Smooth")) view.Reset();
            SaveLayout();
        };
        Controls.Add(grid);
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
    void ToggleSize() {
        collapsed=!collapsed;
        fold.Text=collapsed?"+":"−";
        Arrange();
    }
    void SaveLayout() {
        save(); grid.Refresh(); surface.Invalidate();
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
        moving=null;
        surface.Capture=false;
        surface.Cursor=Cursors.Default;
        SaveLayout();
    }
    void Arrange() {
        var viewport=area();
        if(viewport.Width<=0 || viewport.Height<=0) return;
        var full=new Size(Min(399,viewport.Width),Min(410,viewport.Height-8));
        if(full.Height<=0) return;
        var p=Dashboard.Fit(viewport,collapsed?new Size(full.Width,Bar):full,
            (int)Round(viewport.Width*view.Config.MenuX/100)-full.Width/2,
            (int)Round(viewport.Height*view.Config.MenuY/100));
        Bounds=new Rectangle(p.X,p.Y,full.Width,collapsed?Bar:full.Height);
        grid.Bounds=new Rectangle(1,Bar+31,Width-2,Max(1,Height-Bar-32));
        grid.Visible=!collapsed;
    }
    public void SetOpen(bool open) {
        if(open) {
            collapsed=false; fold.Text="−";
            Arrange(); Show(); BringToFront(); grid.Refresh();
        } else {
            EndMove();
            Hide(); surface.Cursor=Cursors.Default;
            save();
        }
        surface.Invalidate();
    }
}

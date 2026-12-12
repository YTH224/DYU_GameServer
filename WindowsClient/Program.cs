using BattleArena;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Tidebite.Windows;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new ArenaWindow());
    }
}

public sealed class ArenaWindow : Form,IArenaView
{
    readonly GameManager game;
    readonly System.Windows.Forms.Timer frame=new() { Interval=29 };
    readonly Dictionary<string,Bitmap> art=new();
    readonly Dictionary<(int,bool),Font> fonts=new();
    readonly Dictionary<string,TextBox> fields=new();
    readonly HashSet<string> usedFields=new();
    readonly Dictionary<string,string> fieldValues=new();
    readonly HashSet<Keys> held=new();
    readonly string logPath=GameConfig.Argument("-logFile");
    Graphics canvas;
    float scale=1, ox, oy;
    PointF mouse,down;
    PointF? click;
    bool capturing;

    public ArenaWindow()
    {
        Text="TIDEBITE · 물고기 게임";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode=AutoScaleMode.None;
        ClientSize=new Size(1120,680); MinimumSize=new Size(720,470);
        StartPosition=FormStartPosition.CenterScreen;
        DoubleBuffered=true; KeyPreview=true; BackColor=Color.FromArgb(9,28,39);
        string root=Path.Combine(AppContext.BaseDirectory,"Art");
        foreach (string path in Directory.GetFiles(root)) art[Path.GetFileNameWithoutExtension(path)]=new Bitmap(path);
        game=new GameManager(this);
        frame.Tick+=(_,_)=>{ game.TickGame(); Invalidate(); };
        Shown+=(_,_)=>{ game.StartGameClient(); frame.Start(); };
        FormClosed+=(_,_)=>{ frame.Stop(); game.CloseGame(); };
        KeyDown+=(_,e)=>held.Add(e.KeyCode); KeyUp+=(_,e)=>held.Remove(e.KeyCode);
        Deactivate+=(_,_)=>held.Clear();
        MouseMove+=(_,e)=>mouse=Virtual(e.Location);
        MouseDown+=(_,e)=>{ if (e.Button==MouseButtons.Left) down=Virtual(e.Location); };
        MouseUp+=(_,e)=>{ if(e.Button==MouseButtons.Left) { click=Virtual(e.Location); Invalidate(); } };
    }

    PointF Virtual(Point p)=>new((p.X-ox)/scale,(p.Y-oy)/scale);
    static Color ColorOf(Rgba c)=>Color.FromArgb((int)(255*c.A),(int)(255*c.R),(int)(255*c.G),(int)(255*c.B));
    static RectangleF Rect(UiRect r)=>new(r.x,r.y,r.width,r.height);
    Font Face(int size,bool bold)
    {
        if (!fonts.TryGetValue((size,bold),out var font))
            fonts[(size,bold)]=font=new Font("Malgun Gothic",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        return font;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (game==null) return;
        canvas=e.Graphics; canvas.Clear(BackColor);
        canvas.SmoothingMode=SmoothingMode.AntiAlias;
        canvas.InterpolationMode=InterpolationMode.HighQualityBilinear;
        canvas.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        scale=Math.Max(.1f,Math.Min(ClientSize.Width/1120f,ClientSize.Height/680f));
        ox=(ClientSize.Width-1120*scale)/2; oy=(ClientSize.Height-680*scale)/2;
        var state=canvas.Save();
        canvas.TranslateTransform(ox,oy); canvas.ScaleTransform(scale,scale);
        usedFields.Clear(); game.Draw();
        canvas.Restore(state);
        if (!capturing)
            foreach (var (name,field) in fields)
                if (!usedFields.Contains(name) && field.Visible) field.Visible=false;
        click=null; canvas=null;
    }

    public void Fill(UiRect r,Rgba c)
    {
        if (r.width<=0 || r.height<=0) return;
        using var brush=new SolidBrush(ColorOf(c)); canvas.FillRectangle(brush,Rect(r));
    }
    public void Circle(float x,float y,float radius,Rgba c)
    {
        using var brush=new SolidBrush(ColorOf(c)); canvas.FillEllipse(brush,x-radius,y-radius,radius*2,radius*2);
    }
    public void Label(UiRect r,string value,int size,Rgba c,bool bold,TextAlign align)
    {
        using var brush=new SolidBrush(ColorOf(c));
        using var fmt=new StringFormat { LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,
            Alignment=align==TextAlign.Center?StringAlignment.Center:align==TextAlign.Right?StringAlignment.Far:StringAlignment.Near };
        canvas.DrawString(value,Face(size,bold),brush,Rect(r),fmt);
    }
    public void Image(string asset,UiRect r,bool mirrored,float opacity)
    {
        if (!art.TryGetValue(asset,out var image)) return;
        if (!mirrored) { canvas.DrawImage(image,Rect(r)); return; }
        var state=canvas.Save();
        canvas.TranslateTransform(r.xMax,r.y); canvas.ScaleTransform(-1,1);
        canvas.DrawImage(image,0,0,r.width,r.height); canvas.Restore(state);
    }
    public bool Hover(UiRect r)=>r.Contains(mouse.X,mouse.Y);
    bool IArenaView.Click(UiRect r)
    {
        if (capturing || !click.HasValue || !r.Contains(click.Value.X,click.Value.Y) || !r.Contains(down.X,down.Y)) return false;
        click=null; ActiveControl=null; return true;
    }

    public string Field(UiRect r,string title,string value,bool password)
    {
        usedFields.Add(title);
        if (!fields.TryGetValue(title,out var field))
        {
            field=new TextBox {BorderStyle=BorderStyle.None,BackColor=Color.FromArgb(5,25,36),ForeColor=Color.FromArgb(236,247,238),
                UseSystemPasswordChar=password,MaxLength=password?96:128,AccessibleName=title,Text=value};
            fields.Add(title,field); Controls.Add(field);
        }
        if (!field.Visible || (fieldValues.TryGetValue(title,out var last) && last!=value)) field.Text=value;
        if (!field.Visible) field.Visible=true;
        field.Font=Face(Math.Max(11,(int)Math.Round(17*scale)),false);
        field.SetBounds((int)(ox+(r.x+10)*scale),(int)(oy+(r.y+r.height/2)*scale-field.PreferredHeight/2f),
            Math.Max(20,(int)((r.width-20)*scale)),field.PreferredHeight);
        fieldValues[title]=field.Text;
        return field.Text;
    }

    MoveInput IArenaView.Keys()=>new((held.Contains(System.Windows.Forms.Keys.D)?1:0)-(held.Contains(System.Windows.Forms.Keys.A)?1:0),
                                     (held.Contains(System.Windows.Forms.Keys.W)?1:0)-(held.Contains(System.Windows.Forms.Keys.S)?1:0));
    void IArenaView.Capture(string path)
    {
        BeginInvoke((Action)(()=>{
            if (IsDisposed) return;
            capturing=true;
            try
            {
                using var image=new Bitmap(Width,Height);
                DrawToBitmap(image,new Rectangle(0,0,Width,Height));
                image.Save(path,ImageFormat.Png);
            }
            finally { capturing=false; }
        }));
    }
    public void Log(string message)
    {
        if (!string.IsNullOrWhiteSpace(logPath)) File.AppendAllText(logPath,message+Environment.NewLine);
    }
    public void Quit(int exitCode) { Environment.ExitCode=exitCode; BeginInvoke((Action)Close); }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { frame.Dispose(); foreach(var image in art.Values) image.Dispose(); foreach(var font in fonts.Values) font.Dispose(); }
        base.Dispose(disposing);
    }
}

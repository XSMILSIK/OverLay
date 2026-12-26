using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public enum Вид { Авто, Полная, БезЦифрового, Компактная, Игровая }

public class Look {
  [DisplayName("Размер (0.5-3)")] public float Scale { get; set; }
  [DisplayName("Непрозрачность (20-100)")] public int Opacity { get; set; }
  [DisplayName("Клавиатура")] public Вид Layout { get; set; }
  [DisplayName("Показывать клавиатуру")] public bool Keyboard { get; set; }
  [DisplayName("Показывать мышь")] public bool Mouse { get; set; }
  [DisplayName("Русские буквы")] public bool Russian { get; set; }
  [DisplayName("Скругление (0-18)")] public int Round { get; set; }
  [DisplayName("Цвет фона")] public Color Back { get; set; }
  [DisplayName("Цвет клавиш")] public Color Key { get; set; }
  [DisplayName("Цвет букв")] public Color Text { get; set; }
  [DisplayName("Цвет нажатия")] public Color Hit { get; set; }
  [DisplayName("Пропускать клики насквозь")] public bool ClickThrough { get; set; }
  [Category("Ещё"), DisplayName("Шрифт")] [TypeConverter(typeof(FontConverter.FontNameConverter))] public string FontName { get; set; }
  [Category("Ещё"), DisplayName("Размер букв (6-20)")] public float FontSize { get; set; }
  [Category("Ещё"), DisplayName("Зазор между клавишами (0-10)")] public int Gap { get; set; }
  [Category("Ещё"), DisplayName("Толщина рамки (0-5)")] public int Border { get; set; }
  [Category("Ещё"), DisplayName("Цвет рамки")] public Color BorderColor { get; set; }
  [Category("Ещё"), DisplayName("Цвет букв при нажатии")] public Color HitText { get; set; }
  [Category("Ещё"), DisplayName("Шлейф после нажатия, мс (0-2000)")] public int Fade { get; set; }
  [Category("Ещё"), DisplayName("Чувствительность мыши (10-500)")] public int Sens { get; set; }
  [Category("Ещё"), DisplayName("Мышь слева")] public bool MouseLeft { get; set; }
  [Category("Ещё"), DisplayName("Нижняя строка")] public bool Status { get; set; }
  [Category("Ещё"), DisplayName("Только клавиши, без фона")] public bool NoBack { get; set; }
  [Category("Ещё"), DisplayName("Тепловая карта")] public bool Heat { get; set; }
  [Category("Ещё"), DisplayName("Счётчики скорости и CPS")] public bool Stats { get; set; }
  [Browsable(false)] public string Hidden { get; set; }
  [Browsable(false)] public bool SeenNav { get; set; }
  [Browsable(false)] public bool SeenNum { get; set; }
  public Look() {
    Scale = 1; Opacity = 90; Keyboard = Mouse = Russian = true; Round = 6;
    Stats = true; Hidden = ""; FontName = "Segoe UI"; FontSize = 12; Sens = 100; Status = true; BorderColor = Color.Gray; HitText = Color.White;
    Back = Color.FromArgb(24,24,28); Key = Color.FromArgb(52,52,60); Text = Color.White; Hit = Color.OrangeRed;
  }
  public string Write() {
    var s = new StringBuilder();
    foreach (var p in typeof(Look).GetProperties())
      s.AppendLine(p.Name + "=" + TypeDescriptor.GetConverter(p.PropertyType).ConvertToInvariantString(p.GetValue(this, null)));
    return s.ToString();
  }
  public void Read(string line) {
    int i = line.IndexOf('='); if (i < 0) return;
    var p = typeof(Look).GetProperty(line.Substring(0, i)); if (p == null) return;
    try { p.SetValue(this, TypeDescriptor.GetConverter(p.PropertyType).ConvertFromInvariantString(line.Substring(i + 1)), null); } catch { }
  }
  public Look Copy() { var l = new Look(); foreach (var s in Write().Split('\n')) l.Read(s.Trim()); return l; }
  public void Fix() {
    if (!(Scale >= 0.5f)) Scale = 0.5f; if (Scale > 3) Scale = 3;
    Opacity = Math.Max(20, Math.Min(100, Opacity)); Round = Math.Max(0, Math.Min(18, Round));
    if (!(FontSize >= 6)) FontSize = 6; if (FontSize > 20) FontSize = 20;
    Gap = Math.Max(0, Math.Min(10, Gap)); Border = Math.Max(0, Math.Min(5, Border));
    Fade = Math.Max(0, Math.Min(2000, Fade)); Sens = Math.Max(10, Math.Min(500, Sens));
  }
}

class K { public int Id; public string En, Ru; public RectangleF R; }

class Overlay : Form {
  delegate IntPtr Hook(int n, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Hook f, IntPtr mod, uint thread);
  [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
  [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string n);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint t);
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [StructLayout(LayoutKind.Sequential)] struct RID { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
  [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(RID[] d, uint n, uint size);
  [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, byte[] data, ref uint size, uint header);

  Look look = new Look();
  SortedDictionary<string, Look> mine = new SortedDictionary<string, Look>();
  List<K> keys = new List<K>();
  Dictionary<int, int[]> down = new Dictionary<int, int[]>();
  HashSet<int> mouse = new HashSet<int>();
  Hook kh, mh; IntPtr kid, mid;
  float dx, dy, w = 10, h = 10; int wheel, wheelTime, drag; Point grab; string other = "";
  Form settings; NotifyIcon tray; ContextMenuStrip menu = new ContextMenuStrip();
  static string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyOverlay");
  static string file = Path.Combine(dir, "settings.txt");
  static string presets = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "KeyOverlay Presets");
  static string spare = Path.Combine(presets, "_аварийная копия.cfg");
  Dictionary<int, int> released = new Dictionary<int, int>();
  string last = "";
  Dictionary<int, int> count = new Dictionary<int, int>();
  Queue<int> presses = new Queue<int>(), clicks = new Queue<int>(), rclicks = new Queue<int>();
  HashSet<int> tested = new HashSet<int>(), bounce = new HashSet<int>();
  bool test; int most;
  bool picking;
  const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

  protected override bool ShowWithoutActivation { get { return true; } }
  protected override CreateParams CreateParams { get {
    var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x8;
    if (look.ClickThrough) c.ExStyle |= 0x80000 | 0x20;
    return c; } }

  Overlay() {
    FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
    TopMost = true; ShowInTaskbar = false; DoubleBuffered = true; Location = new Point(40, 40);
    Load1(); look.ClickThrough = false; LoadPresets(); Apply();
    Microsoft.Win32.SystemEvents.SessionEnding += (s, e) => Save();
    tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "KeyOverlay", Visible = true, ContextMenuStrip = menu };
    menu.Opening += (s, e) => { BuildMenu(); e.Cancel = false; };
    BuildMenu();
    tray.DoubleClick += (s, e) => Visible = !Visible;
    kh = Keys1; mh = Mouse1;
    kid = SetWindowsHookEx(13, kh, GetModuleHandle(null), 0);
    mid = SetWindowsHookEx(14, mh, GetModuleHandle(null), 0);
    var t = new System.Windows.Forms.Timer { Interval = 16 }; int n = 0;
    t.Tick += (s, e) => {
      dx *= 0.85f; dy *= 0.85f;
      foreach (var id in new List<int>(down.Keys))
        if (Environment.TickCount - down[id][1] > 700 && (GetAsyncKeyState(down[id][0]) & 0x8000) == 0) down.Remove(id);
      if (++n % 300 == 0) Save();
      if (n % 6 == 0 && !menu.Visible && (settings == null || settings.IsDisposed))
        SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
      Invalidate();
    };
    t.Start();
    FormClosed += (s, e) => { Save(); UnhookWindowsHookEx(kid); UnhookWindowsHookEx(mid); tray.Dispose(); };
  }

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    var d = new RID[] { new RID { Page = 1, Usage = 2, Flags = 0x100, Target = Handle } };
    RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(RID)));
  }

  protected override void WndProc(ref Message m) {
    if (m.Msg == 0xFF) {
      uint size = 64; var b = new byte[64]; int head = 8 + 2 * IntPtr.Size;
      if (GetRawInputData(m.LParam, 0x10000003, b, ref size, (uint)head) != uint.MaxValue && (b[head] & 1) == 0) {
        dx = Math.Max(-40, Math.Min(40, dx + BitConverter.ToInt32(b, head + 12) * look.Sens / 200f));
        dy = Math.Max(-40, Math.Min(40, dy + BitConverter.ToInt32(b, head + 16) * look.Sens / 200f));
      }
    }
    base.WndProc(ref m);
  }

  IntPtr Keys1(int n, IntPtr wp, IntPtr lp) {
    if (n >= 0) {
      int vk = Marshal.ReadInt32(lp), sc = Marshal.ReadInt32(lp, 4), fl = Marshal.ReadInt32(lp, 8);
      int id = sc | ((fl & 1) != 0 ? 0x100 : 0);
      if (vk == 0x13) id = 0x200; else if (vk == 0x90) id = 0x45; else if (vk == 0xA1) id = 0x36; else if (vk == 0x2C) id = 0x137;
      bool fake = sc > 0xFF || id == 0x12A || id == 0x136;
      if (!fake) {
        if ((fl & 0x80) != 0) { down.Remove(id); released[id] = Environment.TickCount; }
        else {
          if (!down.ContainsKey(id)) {
            int up; if (released.TryGetValue(id, out up) && Environment.TickCount - up < 30) bounce.Add(id);
            tested.Add(id); most = Math.Max(most, down.Count + 1);
            int c; count.TryGetValue(id, out c); count[id] = c + 1; presses.Enqueue(Environment.TickCount);
            if (vk == 0x48 && (down.ContainsKey(0x1D) || down.ContainsKey(0x11D)) && (down.ContainsKey(0x38) || down.ContainsKey(0x138)))
              BeginInvoke(new Action(() => Visible = !Visible));
          }
          down[id] = new[] { vk, Environment.TickCount };
          if (!keys.Exists(k => k.Id == id)) {
            bool nav = id >= 0x147 && id <= 0x153, num = (sc >= 0x47 && sc <= 0x53 && (fl & 1) == 0) || id == 0x45;
            if (look.Layout == Вид.Авто && ((nav && !look.SeenNav) || (num && !look.SeenNum))) {
              look.SeenNav |= nav; look.SeenNum |= num; Apply(); Save();
            } else other = "Другая: " + (System.Windows.Forms.Keys)vk;
          }
        }
      }
    }
    return CallNextHookEx(kid, n, wp, lp);
  }

  IntPtr Mouse1(int n, IntPtr wp, IntPtr lp) {
    if (n >= 0) {
      int m = (int)wp, data = Marshal.ReadInt32(lp, 8) >> 16;
      if (m == 0x201) clicks.Enqueue(Environment.TickCount);
      if (m == 0x204) rclicks.Enqueue(Environment.TickCount);
      if (m == 0x201) mouse.Add(1); if (m == 0x202) mouse.Remove(1);
      if (m == 0x204) mouse.Add(2); if (m == 0x205) mouse.Remove(2);
      if (m == 0x207) mouse.Add(3); if (m == 0x208) mouse.Remove(3);
      if (m == 0x20B) mouse.Add(3 + data); if (m == 0x20C) mouse.Remove(3 + data);
      if (m == 0x20A) { wheel = Math.Sign(data); wheelTime = Environment.TickCount; }
    }
    return CallNextHookEx(mid, n, wp, lp);
  }

  void Row(float x, int y, string row) {
    foreach (var s in row.Split(' ')) {
      var p = s.Split('|');
      if (p[0] == "_") { x += Num(p[1]); continue; }
      float kw = p.Length > 3 ? Num(p[3]) : 1, kh2 = p.Length > 4 ? Num(p[4]) : 1;
      keys.Add(new K { Id = Convert.ToInt32(p[0], 16), En = p[1], Ru = p.Length > 2 ? p[2] : "",
        R = new RectangleF(x * 40 + 6, y * 40 + 6, kw * 40 - 3, kh2 * 40 - 3) });
      x += kw;
    }
  }
  static float Num(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

  void Apply() {
    look.Fix(); keys.Clear();
    Вид v = test ? Вид.Полная : look.Layout; bool board = look.Keyboard || test;
    bool compact = v == Вид.Компактная, auto = v == Вид.Авто;
    bool nav = v == Вид.Полная || v == Вид.БезЦифрового || (auto && look.SeenNav);
    bool num = v == Вид.Полная || (auto && look.SeenNum);
    int o = compact ? 0 : 1; float width = 0; bool game = v == Вид.Игровая;
    if (board && game) {
      Row(0, 0, "1|Esc 2|1 3|2 4|3 5|4 6|5 7|6");
      Row(0, 1, "F|Tab||1.5 10|Q|Й 11|W|Ц 12|E|У 13|R|К 14|T|Е");
      Row(0, 2, "3A|Caps||1.75 1E|A|Ф 1F|S|Ы 20|D|В 21|F|А 22|G|П");
      Row(0, 3, "2A|Shift||2.25 2C|Z|Я 2D|X|Ч 2E|C|С 2F|V|М");
      Row(0, 4, "1D|Ctrl||1.25 15B|Win||1.25 38|Alt||1.25 39|Space||3");
      width = 7;
    } else if (board) {
      if (!compact) Row(0, 0, "1|Esc _|1 3B|F1 3C|F2 3D|F3 3E|F4 _|.5 3F|F5 40|F6 41|F7 42|F8 _|.5 43|F9 44|F10 57|F11 58|F12");
      Row(0, o, (compact ? "1|Esc" : "29|`|Ё") + " 2|1 3|2 4|3 5|4 6|5 7|6 8|7 9|8 A|9 B|0 C|- D|= E|Back||2");
      Row(0, o+1, @"F|Tab||1.5 10|Q|Й 11|W|Ц 12|E|У 13|R|К 14|T|Е 15|Y|Н 16|U|Г 17|I|Ш 18|O|Щ 19|P|З 1A|[|Х 1B|]|Ъ 2B|\||1.5");
      Row(0, o+2, "3A|Caps||1.75 1E|A|Ф 1F|S|Ы 20|D|В 21|F|А 22|G|П 23|H|Р 24|J|О 25|K|Л 26|L|Д 27|;|Ж 28|'|Э 1C|Enter||2.25");
      Row(0, o+3, "2A|Shift||2.25 2C|Z|Я 2D|X|Ч 2E|C|С 2F|V|М 30|B|И 31|N|Т 32|M|Ь 33|,|Б 34|.|Ю 35|/|. 36|Shift||2.75");
      Row(0, o+4, "1D|Ctrl||1.25 15B|Win||1.25 38|Alt||1.25 39|Space||6.25 138|Alt||1.25 15C|Win||1.25 15D|Menu||1.25 11D|Ctrl||1.25");
      width = 15;
      if (nav) {
        Row(15.25f, 0, "137|PrtSc 46|ScrLk 200|Pause"); Row(15.25f, 1, "152|Ins 147|Home 149|PgUp");
        Row(15.25f, 2, "153|Del 14F|End 151|PgDn"); Row(15.25f, 4, "_|1 148|↑"); Row(15.25f, 5, "14B|← 150|↓ 14D|→");
        width = 18.25f;
      }
      if (num) {
        float x = width + 0.25f;
        Row(x, 1, "45|Num 135|/ 37|* 4A|-"); Row(x, 2, "47|7 48|8 49|9 4E|+||1|2"); Row(x, 3, "4B|4 4C|5 4D|6");
        Row(x, 4, "4F|1 50|2 51|3 11C|Ent||1|2"); Row(x, 5, "52|0||2 53|.");
        width = x + 4;
      }
    }
    w = Math.Max(4, width + (look.Mouse ? 4.5f : 0)) * 40 + 12;
    h = (board ? (compact || game ? 5 : 6) : 5) * 40 + (look.Status || test ? 30 : 12);
    if (look.MouseLeft && look.Mouse) foreach (var k in keys) k.R.X += 180;
    Size = new Size((int)(w * look.Scale), (int)(h * look.Scale));
    Opacity = Math.Min(0.99, look.Opacity / 100.0); BackColor = look.Back;
    TransparencyKey = look.NoBack ? look.Back : Color.Empty;
    if (IsHandleCreated) UpdateStyles();
    Invalidate();
  }

  static Color Mix(Color a, Color b, float t) {
    return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
  }
  void Box(Graphics g, RectangleF r, bool on, float trail = 0) {
    float d = Math.Max(1, Math.Min(look.Round * 2, Math.Min(r.Width, r.Height)));
    using (var p = new GraphicsPath()) using (var b = new SolidBrush(on ? look.Hit : Mix(look.Key, look.Hit, trail))) {
      p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
      p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
      p.CloseFigure(); g.FillPath(b, p);
      if (look.Border > 0) using (var pen = new Pen(look.BorderColor, look.Border)) g.DrawPath(pen, p);
    }
  }

  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.ScaleTransform(look.Scale, look.Scale); g.SmoothingMode = SmoothingMode.AntiAlias;
    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    while (presses.Count > 0 && Environment.TickCount - presses.Peek() > 1000) presses.Dequeue();
    while (rclicks.Count > 0 && Environment.TickCount - rclicks.Peek() > 1000) rclicks.Dequeue();
    while (clicks.Count > 0 && Environment.TickCount - clicks.Peek() > 1000) clicks.Dequeue();
    var off = new List<string>(look.Hidden.Split(','));
    int max = 1; foreach (var c in count.Values) max = Math.Max(max, c);
    int lang = (int)((long)GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero)) & 0x3FF);
    bool ru = lang == 0x19;
    Font font;
    try { font = new Font(look.FontName, look.FontSize, FontStyle.Bold, GraphicsUnit.Pixel); }
    catch { font = new Font("Segoe UI", look.FontSize, FontStyle.Bold, GraphicsUnit.Pixel); }
    using (var f = font) using (var far = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Far })
    using (var hit = new SolidBrush(look.HitText))
    using (var on = new SolidBrush(look.Text)) using (var dim = new SolidBrush(Color.FromArgb(110, look.Text))) {
      foreach (var k in keys) {
        bool gone = off.Contains(k.Id.ToString());
        if (gone && !picking && !test) continue;
        var r = k.R; r.Inflate(-look.Gap / 2f, -look.Gap / 2f);
        bool press = down.ContainsKey(k.Id); int t; float trail = 0;
        if (look.Fade > 0 && released.TryGetValue(k.Id, out t)) trail = Math.Max(0, 1 - (Environment.TickCount - t) / (float)look.Fade);
        int times;
        if (look.Heat && count.TryGetValue(k.Id, out times)) trail = Math.Max(trail, times / (float)max);
        Box(g, r, press, trail);
        bool passed = test && tested.Contains(k.Id);
        if (passed)
          using (var mark = new SolidBrush(bounce.Contains(k.Id) ? Color.FromArgb(255, 205, 120) : Color.FromArgb(215, 245, 215))) g.FillRectangle(mark, r);
        if (gone) using (var cross = new Pen(Color.Red, 3)) g.DrawLine(cross, r.Left, r.Top, r.Right, r.Bottom);
        if (passed) {
          using (var small = new Font("Segoe UI", 11, FontStyle.Bold, GraphicsUnit.Pixel))
          using (var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far }) {
            g.DrawString(k.En, small, Brushes.Black, r.X + 1, r.Y);
            g.DrawString("Pass", small, Brushes.Blue, r, mid);
          }
          continue;
        }
        bool two = look.Russian && k.Ru != "";
        g.DrawString(k.En, f, press ? hit : two && ru ? dim : on, r.X + 2, r.Y + 1);
        if (two) g.DrawString(k.Ru, f, press ? hit : ru ? on : dim, r, far);
      }
      if (look.Mouse) {
        float x = look.MouseLeft ? 8 : w - 4 * 40 - 8;
        bool scr = Environment.TickCount - wheelTime < 200;
        Box(g, new RectangleF(x, 6, 62, 70), mouse.Contains(1)); g.DrawString("ЛКМ", f, on, x + 14, 22); if (look.Stats) g.DrawString(clicks.Count + " CPS", f, on, x + 6, 48);
        Box(g, new RectangleF(x + 96, 6, 62, 70), mouse.Contains(2)); g.DrawString("ПКМ", f, on, x + 110, 22); if (look.Stats) g.DrawString(rclicks.Count + " CPS", f, on, x + 102, 48);
        Box(g, new RectangleF(x + 66, 6, 26, 70), mouse.Contains(3) || scr);
        g.DrawString(scr ? (wheel > 0 ? "↑" : "↓") : "●", f, on, x + 71, 32);
        Box(g, new RectangleF(x, 82, 40, 36), mouse.Contains(5)); g.DrawString("X2", f, on, x + 10, 91);
        Box(g, new RectangleF(x, 122, 40, 36), mouse.Contains(4)); g.DrawString("X1", f, on, x + 10, 131);
        Box(g, new RectangleF(x + 56, 84, 100, 100), false);
        using (var pen = new Pen(look.Hit, 4)) g.DrawLine(pen, x + 106, 134, x + 106 + dx, 134 + dy);
        g.FillEllipse(on, x + 100 + dx, 128 + dy, 12, 12);
      }
      if (look.Status || test) g.DrawString("Кнопок мыши: " + SystemInformation.MouseButtons + "  " + (ru ? "RU" : lang == 9 ? "EN" : "") + "  " + (look.Stats ? "Нажато: " + down.Count + "  Скорость: " + presses.Count + "/с  " : "") +
        (test ? "Проверено " + keys.FindAll(k => tested.Contains(k.Id)).Count + "/" + keys.Count + "  Макс. сразу: " + most + "  " : "") +
        (picking ? "ВЫБОР: щёлкайте по клавишам, готово в меню (ПКМ)" : other), f, on, 6, h - 22);
      g.DrawString("◢", f, dim, w - 16, h - 18);
    }
  }

  protected override void OnMouseDown(MouseEventArgs e) {
    if (e.Button == MouseButtons.Right) { BuildMenu(); menu.Show(Cursor.Position); return; }
    if (picking) {
      var at = new PointF(e.X / look.Scale, e.Y / look.Scale);
      var key = keys.Find(k => k.R.Contains(at));
      if (key != null) {
        var list = new List<string>(look.Hidden.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
        if (!list.Remove(key.Id.ToString())) list.Add(key.Id.ToString());
        look.Hidden = string.Join(",", list); Save(); return;
      }
    }
    drag = e.X > Width - 24 && e.Y > Height - 24 ? 2 : 1; grab = e.Location;
  }
  protected override void OnMouseMove(MouseEventArgs e) {
    if (drag == 1) Location = new Point(Left + e.X - grab.X, Top + e.Y - grab.Y);
    if (drag == 2) { look.Scale = e.X / w; Apply(); }
  }
  protected override void OnMouseUp(MouseEventArgs e) { if (drag != 0) { drag = 0; Save(); } }
  protected override void OnMouseWheel(MouseEventArgs e) { look.Scale += Math.Sign(e.Delta) * 0.1f; Apply(); Save(); }

  void Use(Look l) { look = l.Copy(); Apply(); Save(); if (settings != null) settings.Close(); }

  static Look P(string back, string key, string text, string hit, int round, int op, Вид v) {
    return new Look { Back = ColorTranslator.FromHtml(back), Key = ColorTranslator.FromHtml(key), Text = ColorTranslator.FromHtml(text),
      Hit = ColorTranslator.FromHtml(hit), Round = round, Opacity = op, Layout = v };
  }

  void BuildMenu() {
    menu.Items.Clear();
    menu.Items.Add("Редактор пресетов / настройки…", null, (s, e) => Settings());
    LoadPresets();
    var list = new ToolStripMenuItem("Пресеты"); var del = new ToolStripMenuItem("Удалить свой пресет");
    var built = new Dictionary<string, Look> {
      { "Тёмный", new Look() },
      { "Неон", P("#07001a", "#1b0b45", "#00ffee", "#ff00cc", 14, 90, Вид.БезЦифрового) },
      { "Светлый", P("#e9e9ee", "#ffffff", "#202020", "#2f80ff", 8, 99, Вид.Полная) },
      { "Ретро-терминал", P("#000000", "#0c1f0c", "#33ff33", "#1c8c1c", 0, 85, Вид.Авто) },
      { "Стример (маленький, прозрачный)", P("#101010", "#333333", "#ffffff", "#9146ff", 6, 55, Вид.Компактная) },
      { "Только мышь", P("#202830", "#394856", "#ffffff", "#ffb000", 18, 80, Вид.Авто) } };
    built.Add("Океан", P("#04263b", "#0b4f6c", "#e0fbfc", "#00b4d8", 12, 90, Вид.Полная));
    built.Add("Лава", P("#1a0500", "#4a1003", "#ffd8a8", "#ff4800", 4, 92, Вид.Авто));
    built.Add("Розовый", P("#ffe5ec", "#ffb3c6", "#4a1025", "#fb6f92", 18, 95, Вид.БезЦифрового));
    built.Add("Киберпанк", P("#0d0d0d", "#1f1f1f", "#fcee0a", "#ff003c", 0, 92, Вид.Авто));
    built.Add("Золото", P("#14110a", "#2b2412", "#ffd700", "#b8860b", 9, 92, Вид.Полная));
    built.Add("Игровой WASD", P("#101418", "#263038", "#ffffff", "#00c853", 7, 80, Вид.Игровая));
    built.Add("Без фона, только клавиши", P("#010203", "#2a2a2a", "#ffffff", "#ff8800", 8, 80, Вид.Авто));
    built.Add("Высокий контраст", P("#000000", "#222222", "#ffffff", "#0066ff", 2, 99, Вид.Полная));
    built["Без фона, только клавиши"].NoBack = true;
    built["Киберпанк"].Border = 2; built["Киберпанк"].BorderColor = Color.Cyan; built["Киберпанк"].Fade = 500;
    built["Только мышь"].Keyboard = false; built["Стример (маленький, прозрачный)"].Scale = 0.7f;
    foreach (var p in built) { var l = p.Value; list.DropDownItems.Add(p.Key, null, (s, e) => Use(l)); }
    foreach (var p in mine) {
      var l = p.Value; var name = p.Key;
      list.DropDownItems.Add("★ " + name, null, (s, e) => Use(l));
      del.DropDownItems.Add(name, null, (s, e) => { mine.Remove(name); try { File.Delete(Path.Combine(presets, name + ".txt")); } catch { } });
    }
    menu.Items.Add(list);
    menu.Items.Add("Сохранить как свой пресет…", null, (s, e) => SaveAs());
    if (mine.Count > 0) menu.Items.Add(del);
    menu.Items.Add(look.ClickThrough ? "Выключить «клики насквозь»" : "Клики насквозь (вернуть: значок у часов)", null,
      (s, e) => { look.ClickThrough = !look.ClickThrough; Apply(); Save(); });
    menu.Items.Add("Папка с пресетами", null, (s, e) => Folder());
    menu.Items.Add(picking ? "Готово (закончить выбор клавиш)" : "Выбрать, какие клавиши показывать", null, (s, e) => picking = !picking);
    menu.Items.Add("Показать все клавиши", null, (s, e) => { look.Hidden = ""; Save(); });
    menu.Items.Add("Обнулить тепловую карту", null, (s, e) => count.Clear());
    menu.Items.Add("Спрятать / показать (Ctrl+Alt+H)", null, (s, e) => Visible = !Visible);
    var auto = new ToolStripMenuItem("Запускать вместе с Windows", null, (s, e) => AutoStart(true));
    auto.Checked = AutoStart(false); menu.Items.Add(auto);
    menu.Items.Add(test ? "Закончить проверку клавиатуры" : "Проверка клавиатуры", null, (s, e) => {
      test = !test; tested.Clear(); bounce.Clear(); most = 0; Apply(); });
    menu.Items.Add("Выход", null, (s, e) => Close());
  }

  void Settings() {
    if (settings != null) settings.Close();
    settings = new Form { Text = "Редактор (всё сохраняется сразу)", Size = new Size(560, 680), TopMost = true, StartPosition = FormStartPosition.CenterScreen };
    var grid = new PropertyGrid { Dock = DockStyle.Fill, SelectedObject = look, PropertySort = PropertySort.NoSort };
    grid.PropertyValueChanged += (s, e) => { Apply(); Save(); grid.Refresh(); };
    var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
    AddButton(bar, "Сохранить как пресет", () => SaveAs());
    AddButton(bar, "Открыть пресет из файла", () => {
      using (var d = new OpenFileDialog { InitialDirectory = presets, Filter = "Пресеты|*.txt" })
        if (d.ShowDialog() == DialogResult.OK) Use(ReadLook(d.FileName));
    });
    AddButton(bar, "Папка пресетов", () => Folder());
    AddButton(bar, "Сбросить", () => Use(new Look()));
    settings.Controls.Add(grid); settings.Controls.Add(bar); settings.Show();
  }

  static void AddButton(Control bar, string text, Action act) {
    var b = new Button { Text = text, AutoSize = true }; b.Click += (s, e) => act(); bar.Controls.Add(b);
  }
  bool AutoStart(bool toggle) {
    try {
      using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)) {
        bool is1 = k.GetValue("KeyOverlay") != null;
        if (!toggle) return is1;
        if (is1) k.DeleteValue("KeyOverlay"); else k.SetValue("KeyOverlay", "\"" + Application.ExecutablePath + "\"");
        return !is1;
      }
    } catch (Exception ex) { other = ex.Message; return false; }
  }
  void Folder() {
    try { Directory.CreateDirectory(presets); System.Diagnostics.Process.Start(presets); } catch (Exception ex) { other = ex.Message; }
  }
  static Look ReadLook(string path) {
    var l = new Look();
    try { foreach (var line in File.ReadAllLines(path)) l.Read(line); } catch { }
    return l;
  }
  void LoadPresets() {
    try {
      Directory.CreateDirectory(presets);
      foreach (var p in mine) { var path = Path.Combine(presets, p.Key + ".txt"); if (!File.Exists(path)) Atomic(path, p.Value.Write()); }
      mine.Clear();
      foreach (var path in Directory.GetFiles(presets, "*.txt")) mine[Path.GetFileNameWithoutExtension(path)] = ReadLook(path);
    } catch (Exception ex) { other = "Пресеты: " + ex.Message; }
  }
  void SaveAs() {
    var f = new Form { Text = "Название пресета", ClientSize = new Size(300, 75), TopMost = true, StartPosition = FormStartPosition.CenterScreen };
    var box = new TextBox { Left = 10, Top = 10, Width = 280 };
    var ok = new Button { Text = "Сохранить", Left = 190, Top = 40, Width = 100, DialogResult = DialogResult.OK };
    f.Controls.Add(box); f.Controls.Add(ok); f.AcceptButton = ok;
    if (f.ShowDialog() != DialogResult.OK) return;
    var name = string.Join("_", box.Text.Trim().Split(Path.GetInvalidFileNameChars()));
    if (name == "") return;
    try { Directory.CreateDirectory(presets); Atomic(Path.Combine(presets, name + ".txt"), look.Write()); LoadPresets(); }
    catch (Exception ex) { MessageBox.Show("Не сохранено: " + ex.Message); }
  }

  static void Atomic(string path, string text) {
    var bytes = Encoding.UTF8.GetBytes(text); var tmp = path + ".tmp";
    using (var fs = new FileStream(tmp, FileMode.Create)) { fs.Write(bytes, 0, bytes.Length); fs.Flush(true); }
    if (File.Exists(path)) File.Replace(tmp, path, path + ".bak"); else File.Move(tmp, path);
  }

  void Save() {
    try {
      var text = "[current]\r\n" + look.Write() + "[pos]\r\n" + Left + ";" + Top + "\r\n#end";
      if (text == last) return;
      Directory.CreateDirectory(dir); Atomic(file, text);
      Directory.CreateDirectory(presets); Atomic(spare, text);
      last = text;
    } catch (Exception ex) { other = "Не сохранено: " + ex.Message; }
  }

  void Load1() {
    foreach (var path in new[] { file, file + ".bak", spare, spare + ".bak" }) {
      try {
        var text = File.ReadAllText(path); if (!text.EndsWith("#end")) continue;
        Look target = look; bool pos = false;
        foreach (var line in text.Split(new[] { "\r\n" }, StringSplitOptions.None)) {
          if (line == "[pos]") pos = true;
          else if (line.StartsWith("[preset]")) { pos = false; target = mine[line.Substring(8)] = new Look(); }
          else if (pos) {
            var p = line.Split(';'); if (p.Length < 2) continue;
            var pt = new Point(int.Parse(p[0]), int.Parse(p[1]));
            if (SystemInformation.VirtualScreen.Contains(pt)) Location = pt;
          } else target.Read(line);
        }
        return;
      } catch { }
    }
  }

  [STAThread] static void Main() {
    bool first; using (var m = new Mutex(true, "KeyOverlayOne", out first)) {
      if (!first) return;
      SetProcessDPIAware(); Application.EnableVisualStyles(); Application.Run(new Overlay());
    }
  }
}

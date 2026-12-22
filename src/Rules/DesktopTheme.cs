using System;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// A restrained desktop layout. Reuses existing controls and event handlers.
public static class DesktopTheme
{
    private static readonly Color Ink=Color.FromArgb(36,36,36), Muted=Color.FromArgb(119,119,119),
        Sidebar=Color.FromArgb(247,247,245), Line=Color.FromArgb(230,230,226), Hover=Color.FromArgb(237,237,233);
    private const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    private static T Field<T>(Form f,string name) where T:class {var field=f.GetType().GetField(name,Fields);return field==null?null:field.GetValue(f) as T;}
    private static void Style(Control parent) {
        parent.ForeColor=Ink;
        if(parent is AntdUI.Panel) {var p=(AntdUI.Panel)parent;p.Back=Color.White;p.BackColor=Color.White;p.BorderColor=Line;p.Radius=10;p.BorderWidth=1;}
        var button=parent as AntdUI.Button;
        if(button!=null) {
            button.ColorScheme=AntdUI.TAMode.Light;button.Type=AntdUI.TTypeMini.Default;
            button.DefaultBack=Color.White;button.BackColor=Color.White;button.BackHover=Hover;button.ForeColor=Ink;
            button.DefaultBorderColor=Line;button.BorderWidth=1;button.Radius=8;
            button.Font=new Font("Microsoft YaHei UI",9f,FontStyle.Regular);
        }
        var native=parent as System.Windows.Forms.Button;
        if(native!=null) {native.FlatStyle=FlatStyle.Flat;native.FlatAppearance.BorderColor=Line;native.FlatAppearance.BorderSize=1;native.BackColor=Color.White;native.ForeColor=Ink;}
        var sw=parent as AntdUI.Switch;if(sw!=null)sw.Fill=Ink;
        if(parent is Label) {
            if(parent.Font.Size<10)parent.ForeColor=Muted;
            parent.BackColor=parent.Parent is AntdUI.Panel?Color.White:parent.Parent.BackColor;
        }
        foreach(Control child in parent.Controls)Style(child);
    }
    private static AntdUI.Panel Card(Control page,string title) {
        return page.Controls.OfType<AntdUI.Panel>().First(p=>p.Controls.OfType<Label>().Any(l=>l.Text==title));
    }
    private static void Primary(AntdUI.Button b) {
        if(b==null)return;b.Type=AntdUI.TTypeMini.Default;b.ColorScheme=AntdUI.TAMode.Light;
        b.DefaultBack=Ink;b.BackColor=Ink;b.BackHover=Color.FromArgb(60,60,60);b.ForeColor=Color.White;b.BorderWidth=0;
    }
    private static void CaptureGeometry(Control parent,List<Control> nodes,List<Rectangle> bounds,List<Size> scrollSizes) {
        foreach(Control child in parent.Controls) {
            nodes.Add(child);bounds.Add(child.Bounds);var scroll=child as ScrollableControl;
            scrollSizes.Add(scroll==null?Size.Empty:scroll.AutoScrollMinSize);
            CaptureGeometry(child,nodes,bounds,scrollSizes);
        }
    }
    private static void ScaleGeometry(Control parent,float scale) {
        var nodes=new List<Control>();var bounds=new List<Rectangle>();var scrollSizes=new List<Size>();
        CaptureGeometry(parent,nodes,bounds,scrollSizes);
        parent.SuspendLayout();foreach(var child in nodes)child.SuspendLayout();
        for(int i=0;i<nodes.Count;i++) {
            Rectangle r=bounds[i];nodes[i].SetBounds((int)Math.Round(r.X*scale),(int)Math.Round(r.Y*scale),(int)Math.Round(r.Width*scale),(int)Math.Round(r.Height*scale));
            var scroll=nodes[i] as ScrollableControl;
            if(scroll!=null)scroll.AutoScrollMinSize=new Size((int)Math.Round(scrollSizes[i].Width*scale),(int)Math.Round(scrollSizes[i].Height*scale));
        }
        foreach(var child in nodes)child.ResumeLayout(false);parent.ResumeLayout(false);
    }
    public static void Apply(Form form) {
        // InitializeDashboard has already performed WinForms DPI scaling. Normalize
        // its old geometry before laying out in logical pixels, then scale once.
        float displayScale=Math.Max(1f,form.AutoScaleDimensions.Width/96f);
        form.AutoScaleMode=AutoScaleMode.None;
        ScaleGeometry(form,1f/displayScale);
        float layoutScale=1f;
        Func<int,int> u=value=>(int)Math.Round(value*layoutScale);
        form.SuspendLayout();form.BackColor=Color.White;form.ClientSize=new Size(1080,900);form.MinimumSize=new Size(1024,740);
        form.Text="TaskbarHero 助手";
        var side=form.Controls.OfType<System.Windows.Forms.Panel>().First(p=>p.Dock==DockStyle.Left);
        side.Width=194;side.BackColor=Sidebar;
        var page=Field<System.Windows.Forms.Panel>(form,"dashboardPage");page.BackColor=Color.White;
        var analytics=Field<System.Windows.Forms.Panel>(form,"analyticsPage");if(analytics!=null)analytics.BackColor=Color.White;
        Style(form);
        foreach(Control child in side.Controls) {
            child.BackColor=Sidebar;
            var b=child as AntdUI.Button;
            if(b!=null) {b.SetBounds(12,b.Top,170,b.Height);b.DefaultBack=Sidebar;b.BorderWidth=0;b.ForeColor=Ink;}
            if(child is Label) {
                if(child.Text=="TBH") {child.Text=">_  TaskbarHero";child.SetBounds(20,24,164,30);child.Font=new Font("Segoe UI",14,FontStyle.Bold);child.ForeColor=Ink;}
                else if(child.Text=="挂机助手") {child.Text="你的挂机工作台";child.SetBounds(21,60,156,24);child.Font=new Font("Microsoft YaHei UI",9);child.ForeColor=Muted;}
                else if(child.Text=="后台运行 · 自动恢复")child.Visible=false;
                else if(child.Text=="检查与维护") {child.Text="工具";child.Top=409;child.ForeColor=Muted;}
            }
        }
        Field<Control>(form,"statePill").SetBounds(18,100,158,29);
        Field<Control>(form,"start").SetBounds(14,148,166,42);Primary(Field<AntdUI.Button>(form,"start"));
        Field<Control>(form,"stop").SetBounds(14,196,166,34);
        Field<Control>(form,"overviewNavigation").SetBounds(12,266,170,38);
        Field<Control>(form,"corrosionNavigation").SetBounds(12,310,170,38);
        Field<Control>(form,"analyticsNavigation").SetBounds(12,354,170,38);
        Field<Control>(form,"preview").Top=436;Field<Control>(form,"checkBackground").Top=474;
        Field<Control>(form,"clearSession").Top=550;
        foreach(var b in side.Controls.OfType<AntdUI.Button>())if(b.Text=="打开运行记录")b.Top=512;
        var activity=Card(page,"当前任务");var operations=Card(page,"运行设置");var quality=Card(page,"装备合成品质");
        var synthesis=Card(page,"材料自动合成");
        var materialSave=Field<Control>(form,"saveMaterial");
        var defaultsSave=Field<Control>(form,"saveDefaults");
        var defaultsStatus=Field<Control>(form,"defaultsStatus");
        var materialStatus=Field<Control>(form,"materialStatus");
        var accessories=Card(page,"饰品自动合成");
        var accessorySave=Field<Control>(form,"saveAccessory");
        var accessoryStatus=Field<Control>(form,"accessoryStatus");
        var warehouse=Card(page,"入库规则");var window=Card(page,"游戏窗口");
        foreach(var l in page.Controls.OfType<Label>()) {
            l.BackColor=Color.White;
            if(l.Text=="挂机总览") {l.Font=new Font("Microsoft YaHei UI",20,FontStyle.Regular);l.ForeColor=Ink;l.Top=23;}
            else if(l.Text.StartsWith("F9 可"))l.Visible=false;
        }
        // Compact the controls without changing any selection or default.
        for(int i=0;i<3;i++) {
            var sw=Field<Control>(form,new[]{"chests","materials","background"}[i]);
            int old=sw.Top, y=47+i*48;sw.Top=y;
            foreach(var l in operations.Controls.OfType<Label>())if(l.Top==old||l.Top==old+25)l.Top=y+(l.Top-old);
        }
        var grades=Field<AntdUI.Checkbox[]>(form,"grades");
        for(int i=0;i<grades.Length;i++) {grades[i].Top=69+i/3*39;grades[i].Font=new Font("Microsoft YaHei UI",9);}
        foreach(var check in Field<AntdUI.Checkbox[]>(form,"materialGrades"))check.Font=new Font("Microsoft YaHei UI",9);
        foreach(var button in new[]{defaultsSave,materialSave,accessorySave,Field<Control>(form,"saveCorrosion")}) {
            Action styleSave=delegate {button.BackColor=button.Enabled?Ink:Hover;button.ForeColor=button.Enabled?Color.White:Muted;};
            button.EnabledChanged+=delegate {styleSave();};
            styleSave();
        }
        Field<Control>(form,"backgroundStatus").ForeColor=Muted;
        var saveButton=warehouse.Controls.Find("SaveWarehousePages",true).FirstOrDefault();
        if(saveButton!=null)saveButton.EnabledChanged+=delegate{saveButton.BackColor=saveButton.Enabled?Ink:Hover;saveButton.ForeColor=saveButton.Enabled?Color.White:Muted;};
        var winNote=Field<Control>(form,"windowNote");winNote.Text="支持后台运行和移出屏幕。\n请保持游戏窗口非最小化。";
        Action layout=delegate {
            if(form.IsDisposed)return;
            page.SuspendLayout();int width=Math.Max(u(744),page.ClientSize.Width-u(56));int half=(width-u(16))/2;
            defaultsSave.SetBounds(width-u(102),u(26),u(130),u(32));
            defaultsStatus.SetBounds(u(397),u(26),width-u(513),u(32));
            activity.SetBounds(u(28),u(78),width,u(76));
            Field<Control>(form,"status").SetBounds(u(18),u(40),width-u(36),u(27));
            Field<Control>(form,"backgroundStatus").SetBounds(u(145),u(14),width-u(165),u(22));
            Field<Control>(form,"statistics").Visible=false;
            string[] metricFields={"uptimeValue","chestValue","craftValue","materialCraftValue","storedValue"};
            int durationWidth=Math.Max(u(173),(width-u(48))/5), next=u(28);
            for(int i=0;i<metricFields.Length;i++) {
                var value=Field<Label>(form,metricFields[i]);int w=i==0?durationWidth:(width-durationWidth-u(48))/4;
                value.Parent.SetBounds(next,u(166),w,u(70));value.ForeColor=Ink;
                next+=w+u(12);
                foreach(var caption in value.Parent.Controls.OfType<Label>())caption.Width=w-u(28);
                value.Font=new Font("Segoe UI",20,FontStyle.Regular);value.SetBounds(u(17),u(28),w-u(28),u(38));
            }
            operations.SetBounds(u(28),u(248),half,u(254));quality.SetBounds(u(44)+half,u(248),width-half-u(16),u(254));
            foreach(var sw in operations.Controls.OfType<AntdUI.Switch>())sw.Left=half-u(74);
            Field<Control>(form,"editCorrosion").Left=half-u(84);
            for(int i=0;i<grades.Length;i++) {grades[i].Left=u(18)+i%3*((quality.Width-u(32))/3);grades[i].Width=(quality.Width-u(32))/3;}
            synthesis.SetBounds(u(28),u(514),width,u(98));
            materialSave.SetBounds(width-u(144),u(51),u(126),u(32));
            materialStatus.SetBounds(u(360),u(51),width-u(520),u(32));
            accessories.SetBounds(u(28),u(624),width,u(72));
            accessorySave.SetBounds(width-u(144),u(20),u(126),u(32));
            accessoryStatus.SetBounds(u(424),u(20),width-u(584),u(32));
            warehouse.SetBounds(u(28),u(708),width,u(124));window.SetBounds(u(28),u(844),width,u(104));
            foreach(var label in warehouse.Controls.OfType<Label>()) {
                if(label.Text=="装备")label.SetBounds(u(18),u(45),u(43),u(30));
                else if(label.Text=="材料")label.SetBounds(u(209),u(45),u(43),u(30));
                else if(label.Name=="WarehouseStatus")label.SetBounds(u(123),u(11),width-u(146),u(26));
            }
            foreach(var label in page.Controls.OfType<Label>())if(label.Right>page.ClientSize.Width-u(20))label.Width=Math.Max(1,page.ClientSize.Width-label.Left-u(28));
            var gold=Field<Label>(form,"analysisGold");if(gold!=null)gold.SetBounds(u(16),u(36),Math.Max(1,gold.Parent.Width-u(32)),u(36));
            var save=warehouse.Controls.Find("SaveWarehousePages",true).FirstOrDefault();if(save!=null){save.BackColor=save.Enabled?Ink:Hover;save.ForeColor=save.Enabled?Color.White:Muted;}
            var location=Field<Control>(form,"windowLocation");location.ForeColor=Ink;
            Field<Control>(form,"moveOutside").SetBounds(width-u(334),u(42),u(146),u(38));
            Field<Control>(form,"restoreWindow").SetBounds(width-u(174),u(42),u(154),u(38));
            page.AutoScrollMinSize=new Size(0,u(960));page.ResumeLayout();
        };
        layout();
        ScaleGeometry(form,displayScale);layoutScale=displayScale;
        // DataGridView scales its outer bounds but not its header or row template.
        if(analytics!=null) foreach(var grid in analytics.Controls.Cast<Control>().SelectMany(c=>c.Controls.OfType<DataGridView>())) {
            grid.ColumnHeadersHeight=u(grid.ColumnHeadersHeight);
            grid.RowTemplate.Height=u(grid.RowTemplate.Height);
        }
        Rectangle work=Screen.FromControl(form).WorkingArea;
        form.MinimumSize=new Size(Math.Min(u(1024),work.Width-20),Math.Min(u(740),work.Height-60));
        form.ClientSize=new Size(Math.Min(u(1080),work.Width-40),Math.Min(u(900),work.Height-90));
        page.SizeChanged+=delegate{layout();};
        form.ResumeLayout(true);layout();Update(form);
    }
    public static void Update(Form form) {
        var state=Field<Label>(form,"stateText");var pill=Field<AntdUI.Panel>(form,"statePill");
        if(state!=null&&pill!=null) {
            bool active=state.Text.Contains("运行中"), recovery=state.Text.Contains("恢复");
            pill.Back=active?Color.FromArgb(230,241,232):recovery?Color.FromArgb(249,240,218):Hover;
            pill.BorderWidth=0;pill.BackColor=Sidebar;state.BackColor=Color.Transparent;state.ForeColor=active?Color.FromArgb(49,111,66):recovery?Color.FromArgb(137,98,30):Muted;
        }
        var page=Field<Control>(form,"analyticsPage");bool analysis=page!=null&&page.Visible;
        bool corrosion=Field<Control>(form,"corrosionPage").Visible;
        foreach(string name in new[]{"overviewNavigation","corrosionNavigation","analyticsNavigation"}) {
            var b=Field<AntdUI.Button>(form,name);if(b==null)continue;
            bool selected=name==(analysis?"analyticsNavigation":corrosion?"corrosionNavigation":"overviewNavigation");b.ColorScheme=AntdUI.TAMode.Light;
            b.DefaultBack=selected?Color.FromArgb(231,231,226):Sidebar;b.BackColor=Sidebar;b.ForeColor=Ink;
        }
        Primary(Field<AntdUI.Button>(form,"start"));
    }
}

using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

public static class WarehouseSettings
{
    public const int MaxPage = WarehouseTabs.MaxPage;
    private static readonly WarehousePreferences Current = new WarehousePreferences(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarHeroAssistant", "warehouse-pages.ini"));

    // Zero means the previous settings could not be read. The robot skips storage until a valid mapping is saved.
    public static int EquipmentPage { get { return Current.EquipmentPage; } }
    public static int MaterialPage { get { return Current.MaterialPage; } }
    public static bool AllowsEquipmentGrade(string grade) { return Current.AllowsEquipmentGrade(grade); }

    public static void AddControls(Control card, Control availability, EventHandler configurationChanged)
    {
        AddControls(card, availability, configurationChanged, Current);
    }

    internal static void AddControls(Control card, Control availability, EventHandler configurationChanged, WarehousePreferences settings)
    {
        var heading = new Label { Text = "入库规则", AutoSize = true, BackColor = Color.White,
            ForeColor = Color.FromArgb(28,40,58), Font = new Font(card.Font.FontFamily, 11f, FontStyle.Bold), Location = new Point(18,13) };
        card.Controls.Add(heading);
        var equipment = PageChoice(card,"装备",18);
        var materials = PageChoice(card,"材料",209);
        var save = new Button { Text = "保存规则", Name = "SaveWarehousePages", FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(15,118,110), ForeColor = Color.White, Bounds = new Rectangle(405,45,103,30) };
        save.FlatAppearance.BorderSize = 0;
        card.Controls.Add(save);
        var history = new Button { Text = "入库记录", Name = "WarehouseHistory", BackColor = Color.White,
            Bounds = new Rectangle(521,45,104,30) };
        history.Click += delegate { ShowHistory(card); };
        card.Controls.Add(history);
        var legendary = new CheckBox { Text = "传奇级", AutoSize = true, BackColor = Color.White, Location = new Point(19,89) };
        var immortal = new CheckBox { Text = "不朽级", AutoSize = true, BackColor = Color.White, Location = new Point(117,89) };
        card.Controls.Add(legendary);
        card.Controls.Add(immortal);
        card.Controls.Add(new Label { Text = "仅收勾选品质的武器和护甲。已选合成的品质优先合成。", AutoSize = true,
            BackColor = Color.White, ForeColor = Color.FromArgb(67,82,104), Location = new Point(216,90) });
        var status = new Label { Name = "WarehouseStatus", TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true, BackColor = Color.White, ForeColor = Color.FromArgb(67,82,104), Bounds = new Rectangle(123,11,554,26) };
        card.Controls.Add(status);
        bool updating = false;
        Action refresh = delegate {
            updating = true;
            int equipmentPage = settings.EquipmentPage, materialPage = settings.MaterialPage;
            bool valid = equipmentPage != 0 && materialPage != 0;
            equipment.SelectedIndex = valid ? equipmentPage - 1 : 0;
            materials.SelectedIndex = valid ? materialPage - 1 : 1;
            legendary.Checked = settings.AllowsEquipmentGrade("传奇级");
            immortal.Checked = settings.AllowsEquipmentGrade("不朽级");
            status.Text = !valid ? "仓库设置读取失败，入库已停用。请选择后保存。" :
                (!legendary.Checked && !immortal.Checked ? "装备自动入库已关闭" :
                (availability.Enabled ? "修改后请保存规则" : "暂停挂机后可修改规则"));
            legendary.Enabled = immortal.Enabled = equipment.Enabled = materials.Enabled = availability.Enabled;
            save.Enabled = availability.Enabled && !valid;
            updating = false;
        };
        EventHandler edited = delegate {
            if (updating) return;
            save.Enabled = availability.Enabled && (equipment.SelectedIndex + 1 != settings.EquipmentPage ||
                materials.SelectedIndex + 1 != settings.MaterialPage ||
                legendary.Checked != settings.AllowsEquipmentGrade("传奇级") ||
                immortal.Checked != settings.AllowsEquipmentGrade("不朽级"));
            if (save.Enabled) status.Text = "有未保存的修改，点击保存规则后生效";
            else refresh();
        };
        equipment.SelectedIndexChanged += edited;
        materials.SelectedIndexChanged += edited;
        legendary.CheckedChanged += edited;
        immortal.CheckedChanged += edited;
        availability.EnabledChanged += delegate { refresh(); };
        save.Click += delegate {
            if (!availability.Enabled) return;
            try { settings.Save(equipment.SelectedIndex + 1, materials.SelectedIndex + 1, legendary.Checked, immortal.Checked); }
            catch (IOException ex) { status.Text = "保存失败：" + ex.Message; return; }
            catch (UnauthorizedAccessException ex) { status.Text = "保存失败：" + ex.Message; return; }
            configurationChanged(card, EventArgs.Empty);
            refresh();
            status.Text = legendary.Checked || immortal.Checked ? "规则已保存" : "规则已保存，装备自动入库已关闭";
        };
        refresh();
    }

    internal static string RecentTransfers(string path, bool includeSkipped)
    {
        // The normal log can span months. Read a bounded tail, sharing the live writer.
        const int limit = 2 * 1024 * 1024;
        var lines = new Queue<string>();
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            bool partial = file.Length > limit;
            if (partial) file.Seek(-limit, SeekOrigin.End);
            using (var reader = new StreamReader(file, Encoding.UTF8))
            {
                if (partial) reader.ReadLine();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int separator = line.IndexOf("  ", StringComparison.Ordinal);
                    if (separator < 0) continue;
                    string message = line.Substring(separator + 2);
                    bool skipped = message.StartsWith("入库跳过") || message.StartsWith("暂缓入库");
                    if (!message.StartsWith("已确认入库") && !(includeSkipped && skipped)) continue;
                    if (lines.Count == 40) lines.Dequeue();
                    lines.Enqueue(line);
                }
            }
        }
        if (lines.Count == 0) return "最近的运行日志里还没有入库记录。";
        string[] result = lines.ToArray();
        Array.Reverse(result);
        return String.Join(Environment.NewLine + Environment.NewLine, result);
    }

    private static void ShowHistory(Control owner)
    {
        var window = new Form { Text = "最近 40 条入库记录 · 最新在前", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(680,420), Font = owner.Font, MinimizeBox = false };
        var log = new TextBox { Multiline = true, ReadOnly = true, BackColor = Color.White, Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46 };
        var refresh = new Button { Text = "刷新记录", Width = 106, Height = 32 };
        var skipped = new CheckBox { Text = "同时显示跳过和暂缓原因", AutoSize = true, Margin = new Padding(15,9,3,3) };
        bar.Controls.Add(refresh);
        bar.Controls.Add(skipped);
        EventHandler reload = delegate {
            try { log.Text = RecentTransfers(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"运行记录.txt"), skipped.Checked); }
            catch (IOException ex) { log.Text = "无法读取运行记录。" + ex.Message; }
            catch (UnauthorizedAccessException ex) { log.Text = "无法读取运行记录。" + ex.Message; }
            log.Select(0,0);
            log.ScrollToCaret();
        };
        refresh.Click += reload;
        skipped.CheckedChanged += reload;
        window.Padding = new Padding(14);
        window.Controls.Add(log);
        window.Controls.Add(bar);
        window.Shown += reload;
        window.Show(owner.FindForm());
    }

    private static ComboBox PageChoice(Control card, string category, int x)
    {
        card.Controls.Add(new Label { Text = category, BackColor = Color.White, TextAlign = ContentAlignment.MiddleLeft,
            Bounds = new Rectangle(x,45,43,30) });
        var choice = new ComboBox { AccessibleName = category + "入库目标", DropDownStyle = ComboBoxStyle.DropDownList,
            Bounds = new Rectangle(x + 48,48,107,28) };
        for (int page=1; page<=MaxPage; page++) choice.Items.Add(page + " 号仓库");
        card.Controls.Add(choice);
        return choice;
    }
}

internal sealed class WarehousePreferences
{
    private readonly string path;
    private sealed class Pages
    {
        internal readonly int Equipment, Materials;
        internal readonly bool Legendary, Immortal;
        internal Pages(int equipment, int materials, bool legendary = true, bool immortal = true)
        {
            Equipment = equipment;
            Materials = materials;
            Legendary = legendary;
            Immortal = immortal;
        }
    }
    private volatile Pages current;
    internal int EquipmentPage { get { return current.Equipment; } }
    internal int MaterialPage { get { return current.Materials; } }
    internal bool AllowsEquipmentGrade(string grade)
    {
        Pages saved = current;
        if (saved.Equipment == 0) return false;
        return (grade == "传奇级" && saved.Legendary) || (grade == "不朽级" && saved.Immortal);
    }

    internal WarehousePreferences(string path)
    {
        this.path = path;
        current = new Pages(0,0);
        try
        {
            string[] lines = File.ReadAllLines(path);
            int equipment, materials;
            if ((lines.Length != 2 && lines.Length != 4) || !ReadPage(lines[0], "equipment=", out equipment) ||
                !ReadPage(lines[1], "materials=", out materials)) return;
            if (lines.Length == 2)
                current = new Pages(equipment, materials);
            else if ((lines[2] == "legendary=0" || lines[2] == "legendary=1") &&
                     (lines[3] == "immortal=0" || lines[3] == "immortal=1"))
                current = new Pages(equipment, materials, lines[2] == "legendary=1", lines[3] == "immortal=1");
        }
        catch (FileNotFoundException) { current = new Pages(1,2); }
        catch (DirectoryNotFoundException) { current = new Pages(1,2); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool ReadPage(string line, string prefix, out int page)
    {
        page = 0;
        return line.StartsWith(prefix, StringComparison.Ordinal) && Int32.TryParse(line.Substring(prefix.Length), NumberStyles.None,
            CultureInfo.InvariantCulture, out page) && page >= 1 && page <= WarehouseSettings.MaxPage;
    }

    internal void Save(int equipment, int materials)
    {
        Save(equipment, materials, current.Legendary, current.Immortal);
    }

    internal void Save(int equipment, int materials, bool legendary, bool immortal)
    {
        if (equipment < 1 || equipment > WarehouseSettings.MaxPage || materials < 1 || materials > WarehouseSettings.MaxPage)
            throw new ArgumentOutOfRangeException("page");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllLines(temp, new[] { "equipment=" + equipment.ToString(CultureInfo.InvariantCulture),
                "materials=" + materials.ToString(CultureInfo.InvariantCulture),
                "legendary=" + (legendary ? "1" : "0"), "immortal=" + (immortal ? "1" : "0") });
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
            current = new Pages(equipment,materials,legendary,immortal);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}

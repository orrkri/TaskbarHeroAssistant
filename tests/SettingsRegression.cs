using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal static class SettingsRegression
{
    private static int passed;
    private static void Check(bool success, string name)
    {
        if (!success) throw new Exception(name);
        Console.WriteLine("PASS " + name);
        passed++;
    }

    [STAThread]
    static void Main()
    {
        string directory = Path.Combine(Path.GetTempPath(),"TaskbarHero-Warehouse-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory,"settings.ini");
        try
        {
            var state = new WarehousePreferences(path);
            Check(state.EquipmentPage == 1 && state.MaterialPage == 2 && !File.Exists(path),"first run defaults");
            Check(state.AllowsEquipmentGrade("传奇级") && state.AllowsEquipmentGrade("不朽级") &&
                !state.AllowsEquipmentGrade("稀有级") && !state.AllowsEquipmentGrade(null),"strict default grades");
            Directory.CreateDirectory(directory);
            File.WriteAllText(path,"equipment=2\nmaterials=1");
            state = new WarehousePreferences(path);
            Check(state.EquipmentPage == 2 && state.MaterialPage == 1 && state.AllowsEquipmentGrade("传奇级") &&
                state.AllowsEquipmentGrade("不朽级"),"legacy mapping keeps both eligible grades");
            state.Save(2,1);
            state = new WarehousePreferences(path);
            Check(state.EquipmentPage == 2 && state.MaterialPage == 1,"restart preserves swapped mapping");
            state.Save(2,2);
            state = new WarehousePreferences(path);
            Check(state.EquipmentPage == 2 && state.MaterialPage == 2,"same page supported");
            bool rejected = false;
            try { state.Save(1, WarehouseSettings.MaxPage+1); } catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(rejected && new WarehousePreferences(path).EquipmentPage == 2,"invalid pair does not partially persist");
            using(var held = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                bool blocked = false;
                try { state.Save(1,1); } catch (IOException) { blocked = true; }
                Check(blocked && state.EquipmentPage == 2 && new WarehousePreferences(path).MaterialPage == 2,"failed replace keeps both settings");
            }
            foreach (var text in new[] {"equipment=1", "equipment=1\nmaterials=0", "equipment=1\nmaterials=2\nextra=1", "equipment=x\nmaterials=1",
                "equipment=1\nmaterials=2\nlegendary=2\nimmortal=1"})
            {
                File.WriteAllText(path,text);
                state = new WarehousePreferences(path);
                Check(state.EquipmentPage == 0 && state.MaterialPage == 0,"damaged settings disable both routes");
            }
            using (var card = new Panel()) using (var enabled = new CheckBox())
            {
                int callbacks = 0;
                WarehouseSettings.AddControls(card,enabled,delegate { callbacks++; },state);
                var boxes = card.Controls.OfType<ComboBox>().ToArray();
                Check(boxes.All(b=>b.Items.Count==3),"all three warehouses are selectable");
                var save = card.Controls.OfType<Button>().Single(b => b.Name == "SaveWarehousePages");
                var grades = card.Controls.OfType<CheckBox>().ToArray();
                Check(save.Enabled && save.CanSelect && state.EquipmentPage == 0,"settings UI can repair invalid configuration");
                save.PerformClick();
                Check(state.EquipmentPage == 1 && state.MaterialPage == 2 && callbacks == 1 && !save.Enabled,"repair saves both defaults");
                boxes[1].SelectedIndex = 0;
                Check(save.Enabled && state.MaterialPage == 2,"edits stay pending until saved");
                enabled.Enabled = false;
                Check(!save.Enabled && boxes.All(b => !b.Enabled) && state.MaterialPage == 2,"running locks both selectors and discards unsaved draft");
                enabled.Enabled = true;
                boxes[0].SelectedIndex = 1;
                save.PerformClick();
                state = new WarehousePreferences(path);
                Check(state.EquipmentPage == 2 && state.MaterialPage == 2 && callbacks == 2,"paused UI saves and notifies the session");
                grades[0].Checked = true;
                grades[1].Checked = false;
                save.PerformClick();
                state = new WarehousePreferences(path);
                Check(state.AllowsEquipmentGrade("传奇级") && !state.AllowsEquipmentGrade("不朽级"),"grade selection survives restart");
                grades[0].Checked = false;
                save.PerformClick();
                state = new WarehousePreferences(path);
                Check(!state.AllowsEquipmentGrade("传奇级") && !state.AllowsEquipmentGrade("不朽级") && state.MaterialPage == 2,
                    "equipment off leaves material mapping available");
                enabled.Enabled = false;
                Check(grades.All(g => !g.Enabled) && card.Controls["WarehouseHistory"].Enabled,"history available during work");
            }
            state.Save(3,1,false,true);state=new WarehousePreferences(path);
            Check(state.EquipmentPage==3 && state.MaterialPage==1 && !state.AllowsEquipmentGrade("传奇级") && state.AllowsEquipmentGrade("不朽级"),"third page survives restart with grade preferences preserved");
            File.WriteAllLines(path, new[]{"12-03 15:01:00  已确认入库：A", "12-03 15:01:01  运行心跳：已确认入库：A",
                "12-03 15:01:02  入库跳过 B"});
            Check(!WarehouseSettings.RecentTransfers(path,false).Contains("跳过"),"default view keeps successful transfers visible");
            string history = WarehouseSettings.RecentTransfers(path,true);
            Check(history.StartsWith("12-03 15:01:02") && history.Contains("入库：A") && !history.Contains("运行心跳"),
                "newest first without duplicate heartbeat messages");
            Console.WriteLine(passed + " checks passed");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (Directory.Exists(directory)) Directory.Delete(directory);
        }
    }
}

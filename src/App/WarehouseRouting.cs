using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Threading;
using System.Text.RegularExpressions;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("TaskbarHeroAssistant")]

// These methods are called by the existing inventory worker. Only numbered tabs are clicked.
internal static class WarehouseRouting
{
    private static readonly DateTime[] retryAfter = new DateTime[WarehouseTabs.MaxPage + 1];

    internal static void Reset() { Array.Clear(retryAfter, 0, retryAfter.Length); receiptCaption = null; }
    internal static int Destination(bool material) { return material ? WarehouseSettings.MaterialPage : WarehouseSettings.EquipmentPage; }
    private static bool Waiting(int page) { return page < 1 || page > WarehouseTabs.MaxPage || DateTime.UtcNow < retryAfter[page]; }
    internal static bool AllDeferred(bool storeMaterials) { return Waiting(Destination(false)) && (!storeMaterials || Waiting(Destination(true))); }
    internal static string TransferLabel(int page) { return "入库核对通过 → " + page + " 号仓库："; }

    private static string Title(string text)
    {
        string first = text.Trim().Split('\r','\n')[0];
        return Regex.Replace(Recognition.Compact(first), "(普通|罕见|稀有|传奇|不朽|至宝|超凡|天界|神圣|宇宙)级.*$", "");
    }

    private static string Describe(string text)
    {
        string grade = Recognition.GradeName(Recognition.TooltipGrade(text));
        string name = Title(text);
        return DisplayName(name) + "（" + grade + "）";
    }

    private static string DisplayName(string name)
    {
        return name.Length == 0 || name == "口" ? "名称未读清" : name;
    }

    // Only the second hover can supply a header. Delay extra OCR until the
    // transfer is confirmed, and never feed its output into the item cache.
    [ThreadStatic] private static MaterialCaption receiptCaption;

    private sealed class MaterialCaption
    {
        internal string Source;
        internal string Label;
        internal Pixels Header;
        internal CancellationToken Token;

        internal string Read(string original)
        {
            if (!object.ReferenceEquals(original,Source) || Header == null || Token.IsCancellationRequested) return null;
            string name = Title(Source);
            Grade grade = Recognition.TooltipGrade(Source);
            using (var top = Header.Crop(new Rectangle(0,0,Header.W,Header.H)))
            {
                if (!Recognition.IsMaterial(name))
                {
                    string title = Recognition.ReadItemLine(top,new Rectangle(8,6,204,18),Token);
                    if (Recognition.IsMaterial(title)) name = title;
                }
                if (grade == Grade.Unknown)
                {
                    string line = Label ?? Recognition.ReadItemLine(top,new Rectangle(54,34,54,18),Token);
                    foreach (Grade candidate in Recognition.AllGrades)
                        if (line == Recognition.GradeName(candidate)) grade = candidate;
                }
                return DisplayName(name) + "（" + Recognition.GradeName(grade) + "）";
            }
        }
    }

    private static void KeepHeader(Bitmap crop, string label, CancellationToken token)
    {
        if (receiptCaption == null || receiptCaption.Header != null || crop.Width < 212 || crop.Height < 52) return;
        using (var top = crop.Clone(new Rectangle(0,0,212,52),PixelFormat.Format32bppArgb))
            receiptCaption.Header = new Pixels(top);
        receiptCaption.Label = label;
        receiptCaption.Token = token;
    }

    internal static string Receipt(string text, int page, bool material)
    {
        var caption = receiptCaption;
        receiptCaption = null;
        string detail = null;
        if (material && caption != null)
        {
            try { detail = caption.Read(text); }
            catch (OperationCanceledException) { }
            catch (InvalidOperationException) { }
        }
        return "已确认入库：" + (material ? "材料 " : "装备 ") + (detail ?? Describe(text)) + " → " + page +
            " 号仓库。累计武器护甲 ";
    }

    // Isolating the title avoids stray digits from the item icon. The red
    // channel retains both orange and red lettering at the native font size.
    private static string ReadTitle(Bitmap crop, CancellationToken token)
    {
        int width = (crop.Width - 12) * 2;
        using (var line = new Bitmap(width + 12, 60))
        {
            using (Graphics g = Graphics.FromImage(line))
            {
                g.Clear(Color.White);
                g.DrawImage(crop,new Rectangle(6,12,width,36),6,6,width/2,18,GraphicsUnit.Pixel);
            }
            for (int y=12;y<48;y++)
            for (int x=6;x<width+6;x++)
            {
                int k=255-line.GetPixel(x,y).R;
                line.SetPixel(x,y,Color.FromArgb(k,k,k));
            }
            return Regex.Replace(Recognition.Compact(Recognition.ReadLarge(line,token)),@"[^\u4e00-\u9fff]","");
        }
    }

    // OCR can drop the first glyph of 稀有级 on a single reliquary. Only a
    // known equipment title plus the native caption can exclude it from storage.
    private static bool IsLowReliquary(string text, string label)
    {
        if (label != "普通级" && label != "罕见级" && label != "稀有级") return false;
        string title = Title(text);
        string compact = Recognition.Compact(text);
        return title.EndsWith("圣物匣", StringComparison.Ordinal) && EquipmentRules.IsKnownEquipment(title) &&
            compact.Contains("固有属性") && !Regex.IsMatch(compact, "材料|灵魂石|(普通|罕见|稀有|传奇|不朽|至宝|超凡|天界|神圣|宇宙)级");
    }

    // The cyan title bar sits above the black body detected by TooltipBodies.
    // Read it only for a single storage tooltip, never for a cube ingredient.
    private static bool IsEmptySoulStone(Bitmap frame, Rectangle target, Bitmap body, CancellationToken token)
    {
        if (target.Top < 28 || target.Width != 220) return false;
        foreach (int x in new[] { target.Left + 22, target.Right - 22 })
        {
            Color c = frame.GetPixel(x,target.Top - 10);
            if (c.R > 45 || c.G < 130 || c.B < 210) return false;
        }
        using (var header = frame.Clone(new Rectangle(target.X,target.Top-28,target.Width,28),PixelFormat.Format32bppArgb))
            return ReadTitle(header,token) == "空灵魂石折磨" &&
                Recognition.ReadItemLine(body,new Rectangle(54,11,52,20),token) == "天界级" &&
                Recognition.ReadItemLine(body,new Rectangle(68,28,62,21),token) == "灵魂石";
    }

    internal static string ReadTarget(Bitmap frame, List<Rectangle> bodies, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Rectangle target = CorrosionTooltipEvidence.StoragePanel(frame, bodies);
        if (target.IsEmpty) throw new InvalidOperationException("未能读清背包目标框。");
        string ordinary = CorrosionTooltipEvidence.ReadStorageExclusion(frame, bodies);
        if (ordinary != null) return ordinary;
        using (var crop = frame.Clone(target, PixelFormat.Format32bppArgb))
        {
            string label = CorrosionTooltipEvidence.StorageGrade(crop);
            // A comparison only appears for equipment. Even a clipped pair
            // can exclude a lower tier without waiting for full OCR.
            if (bodies.Count == 2 && (label == "普通级" || label == "罕见级" || label == "稀有级"))
                return label;
            if (label == "传奇级" || label == "不朽级")
            {
                string title = ReadTitle(crop, token);
                if (EquipmentRules.IsKnownEquipment(title)) return title + "\n" + label;
            }
            string text = Recognition.ReadLarge(crop, token);
            string compact = Recognition.Compact(text);
            if (Regex.IsMatch(compact, "已装备|EQUIP|E[A-Z0-9]{0,8}PPED", RegexOptions.IgnoreCase))
                throw new InvalidOperationException("未能读清背包物品名称。");
            // On some blue cards the full read begins with the grade or the
            // type, omitting the title. Only an exact catalog name can repair it.
            if (bodies.Count == 1 && label == "稀有级" && compact.Contains("材料") &&
                !Recognition.IsMaterial(text) && !EquipmentRules.IsKnownEquipment(Title(text)) &&
                !Regex.IsMatch(compact, "需要等级|每秒攻击|固有属性|(普通|罕见|传奇|不朽|至宝|超凡|天界|神圣|宇宙)级"))
            {
                string title = Recognition.ReadItemLine(crop,new Rectangle(8,6,204,18),token);
                if (MaterialRecognitionFix.IsKnownTitle(title) && !EquipmentRules.IsKnownEquipment(title) &&
                    Recognition.ReadItemLine(crop,new Rectangle(54,34,90,18),token) == label)
                    return title + "\n" + label;
            }
            if (Title(text).Length < 1) throw new InvalidOperationException("未能读清背包物品名称。");
            if (bodies.Count == 1 && label == null && !EquipmentRules.IsKnownEquipment(Title(text)) &&
                !Regex.IsMatch(compact,"需要等级|每秒攻击|固有属性|(普通|罕见|稀有|传奇|不朽|至宝|超凡|神圣|宇宙)级") &&
                IsEmptySoulStone(frame,target,crop,token))
                return "空灵魂石-折磨\n天界级\n灵魂石";
            if (Recognition.IsMaterial(text))
            {
                if (bodies.Count != 1 || Regex.IsMatch(compact, "需要等级|每秒攻击|固有属性") || EquipmentRules.IsKnownEquipment(Title(text)))
                    throw new InvalidOperationException("未能读清材料身份，提示包含装备特征。");
                KeepHeader(crop,label,token);
                return text;
            }
            Grade grade = Recognition.TooltipGrade(text);
            // A shard has a soul-stone type line and no equipment comparison.
            // Keep this correction local to storage, outside the cube allowlist.
            if (bodies.Count == 1 && label == "传奇级" && (grade == Grade.Unknown || grade == Grade.Legendary) &&
                !EquipmentRules.IsKnownEquipment(Title(text)) && !Regex.IsMatch(compact,"需要等级|每秒攻击|固有属性|不朽级|至宝级|超凡级|天界级|神圣级|宇宙级") &&
                Recognition.ReadItemLine(crop,new Rectangle(8,6,204,18),token) == "灵魂石碎片" &&
                Recognition.ReadItemLine(crop,new Rectangle(54,33,150,41),token) == "传奇级灵魂石")
                return "灵魂石碎片\n传奇级\n灵魂石";
            if (grade == Grade.Unknown && bodies.Count == 1 && IsLowReliquary(text, label)) return label;
            if (grade == Grade.Unknown)
                throw new InvalidOperationException("未能读清背包物品品质。");
            if (grade == Grade.Legendary || grade == Grade.Immortal)
            {
                if (label == null && bodies.Count == 2 && compact.Contains("固有属性") &&
                    CorrosionTooltipEvidence.MatchesComparisonGrade(crop,Recognition.GradeName(grade)) &&
                    Recognition.ReadItemLine(crop,new Rectangle(54,34,90,18),token) == Recognition.GradeName(grade))
                {
                    string title = Recognition.ReadItemLine(crop,new Rectangle(8,6,204,18),token);
                    // A known accessory is a valid exclusion, never eligible gear.
                    if (EquipmentRules.IsKnownEquipment(title) && (EquipmentRules.IsWeaponOrArmor(title) || EquipmentRules.IsAccessory(title)) &&
                        (!EquipmentRules.IsKnownEquipment(Title(text)) || title == Title(text)))
                        return title + "\n" + Recognition.GradeName(grade);
                }
                if (Regex.IsMatch(compact, "至宝级|超凡级|天界级|神圣级|宇宙级") ||
                    label != Recognition.GradeName(grade) || !EquipmentRules.IsKnownEquipment(Title(text)))
                    throw new InvalidOperationException("未能读清背包装备名称或品质字样。");
            }
            return text;
        }
    }

    internal static bool CachedEquipmentAllowed(string text)
    {
        return Recognition.IsWantedEquipment(text) &&
            WarehouseSettings.AllowsEquipmentGrade(Recognition.GradeName(Recognition.TooltipGrade(text)));
    }

    internal static bool Admit(GameRobot robot, string text, bool material, bool eligibleEquipment)
    {
        if (material) return Recognition.IsMaterial(text);
        if (!Recognition.IsWantedEquipment(text))
        {
            Grade low = Recognition.TooltipGrade(text);
            if (!Recognition.IsMaterial(text) && low != Grade.Unknown)
                robot.Say("入库跳过：" + (Title(text).Length == 0 ? Recognition.GradeName(low) : Describe(text)) + " 不在装备入库范围。");
            return false;
        }
        string grade = Recognition.GradeName(Recognition.TooltipGrade(text));
        if (eligibleEquipment && WarehouseSettings.AllowsEquipmentGrade(grade)) return true;
        robot.Say("入库跳过：" + Describe(text) + (eligibleEquipment ? " 未勾选该品质。" : " 已选合成。"));
        return false;
    }

    private static void Defer(GameRobot robot, int page, string reason)
    {
        retryAfter[page] = DateTime.UtcNow.AddMinutes(1);
        robot.Say("暂缓入库：" + page + " 号仓库" + reason + "，该页物品留在背包，一分钟后重试。");
    }

    internal static void Deferred(GameRobot robot, int page) { Defer(robot, page, "没有可确认的空格"); }

    private static int Active(Scene scene)
    {
        if (scene == null || scene.Frame == null || !scene.Stash.HasValue || scene.Cube.HasValue) return 0;
        Pixels frame = scene.Frame;
        return WarehouseTabs.ActivePage(frame.Data, frame.W, frame.H, scene.Stash.Value);
    }

    internal static bool IsPage(Scene scene, int page) { return page > 0 && Active(scene) == page; }

    private static bool CanSelect(Scene scene, int page)
    {
        if (Active(scene) == 0) return false;
        Pixels frame = scene.Frame;
        return WarehouseTabs.CanSelect(frame.Data, frame.W, frame.H, scene.Stash.Value, page);
    }

    private static bool SameItem(Scene fresh, Scene original, Rectangle slot, ulong before)
    {
        return fresh != null && fresh.Frame != null && original.Hero.HasValue && original.Stash.HasValue &&
            fresh.Hero == original.Hero && fresh.Stash == original.Stash && !fresh.Cube.HasValue &&
            fresh.InventoryGridKnown && fresh.InventoryOffset == original.InventoryOffset &&
            fresh.InventoryItems().Contains(slot) && fresh.Frame.Hash(slot) == before;
    }

    private static Scene SelectPage(GameRobot robot, Scene original, Rectangle slot, ulong before, int page)
    {
        if (Waiting(page)) return null;
        Scene fresh = robot.See();
        if (!SameItem(fresh, original, slot, before)) return null;
        if (IsPage(fresh, page)) return fresh;
        if (!CanSelect(fresh, page))
        {
            Defer(robot, page, "页签未能确认");
            return null;
        }
        // The target must still be a numbered tab immediately before the click.
        bool guardRejected = false;
        try
        {
            robot.Click(WarehouseTabs.TabPoint(fresh.Stash.Value, page), false, delegate {
                Scene check = robot.See();
                guardRejected = !SameItem(check, original, slot, before) || !CanSelect(check, page);
                return !guardRejected;
            }, true, null, true);
        }
        catch (InvalidOperationException)
        {
            if (!guardRejected) throw;
            Defer(robot, page, "点击前页签或背包物品有变化");
            return null;
        }
        for (int attempt = 0; attempt < 6; attempt++)
        {
            fresh = robot.See();
            if (!SameItem(fresh, original, slot, before)) return null;
            if (IsPage(fresh, page)) return fresh;
            if (attempt < 5) robot.Wait(120);
        }
        Defer(robot, page, "切换后未能确认页号");
        return null;
    }

    internal static bool SameTarget(string initial, string current, bool material)
    {
        if (Title(initial).Length == 0 || Title(initial) != Title(current) ||
            Recognition.TooltipGrade(initial) != Recognition.TooltipGrade(current)) return false;
        if (material) return Recognition.IsMaterial(initial) && Recognition.IsMaterial(current);
        return Recognition.IsWantedEquipment(initial) && Recognition.IsWantedEquipment(current) &&
            WarehouseSettings.AllowsEquipmentGrade(Recognition.GradeName(Recognition.TooltipGrade(current)));
    }

    // Older executables in the same directory share this DLL. They cannot
    // supply an independently verified backpack target.
    internal static Scene Prepare(GameRobot robot, Scene original, Rectangle slot, ulong before, int page)
    {
        robot.Say("入库跳过：旧版无法核实背包目标，请打开“连续运行版”后再入库。");
        return null;
    }

    internal static Scene PrepareChecked(GameRobot robot, Scene original, Rectangle slot, ulong before, int page, string text, bool material)
    {
        receiptCaption = null;
        if (!material && Recognition.Quality(original.Frame,slot) != Grade.Higher)
        {
            robot.Say("入库跳过：" + Describe(text) + " → " + page + " 号仓库，背包原格未确认为高品质。");
            return null;
        }
        if (SelectPage(robot, original, slot, before, page) == null) return null;
        // Moving off the item between reads dismisses any stale comparison.
        // After a tab change we require a fresh hover of the same backpack slot.
        string current = null;
        MaterialCaption caption = null;
        if (material && (!Recognition.IsMaterial(Title(text)) || Recognition.TooltipGrade(text) == Grade.Unknown))
            receiptCaption = caption = new MaterialCaption { Source = text };
        try { current = robot.ReadWarehouseTarget(slot); }
        catch (InvalidOperationException error)
        {
            if (!error.Message.StartsWith("未能读清") && !error.Message.StartsWith("OCR 超时")) throw;
        }
        finally { receiptCaption = null; }
        robot.Park();
        Scene fresh = robot.See();
        if (current != null && SameTarget(text,current,material) && page == Destination(material) &&
            IsPage(fresh,page) && SameItem(fresh,original,slot,before))
        {
            receiptCaption = caption;
            return fresh;
        }
        robot.Say("入库跳过：" + Describe(text) + " → " + page + " 号仓库，二次核对未通过。");
        return null;
    }
}

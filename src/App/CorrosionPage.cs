using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Checkbox = AntdUI.Checkbox;
using Button = System.Windows.Forms.Button;

internal sealed partial class AssistantV2
{
	private readonly AntdUI.Button corrosionNavigation = new AntdUI.Button();
	private readonly Panel corrosionPage = new Panel();
	private readonly Checkbox[] corrosionGrades = new Checkbox[10];
	private readonly Checkbox[] corrosionKinds = new Checkbox[3];
	private readonly RadioButton corrosionFirst = new RadioButton();
	private readonly RadioButton corrosionLeftovers = new RadioButton();
	private readonly Button saveCorrosion = new Button(), editCorrosion = new Button();
	private Label corrosionSummary, corrosionSaveStatus, corrosionHint, corrosionTotal, corrosionTask;
	private readonly Label[] corrosionRows = new Label[10];

	private void ShowCorrosionPage()
	{
		combatPanel.SetPageVisible(false);
		dashboardPage.Visible = analyticsPage.Visible = false;
		corrosionPage.Visible = true;
		corrosionPage.BringToFront();
		RefreshControls();
		RefreshCorrosionStatistics();
	}

	private void InitializeCorrosionPage(Color[] palette)
	{
		var page = corrosionPage;
		page.Dock = DockStyle.Fill;
		page.BackColor = Color.White;
		page.AutoScroll = true;
		page.AutoScrollMinSize = new Size(784, 694);
		Controls.Add(page);
		UiLabel(page, "自动腐蚀", 28, 21, 166, 40, 20, Ink, true);
		corrosionSaveStatus = UiLabel(page, "", 276, 25, 326, 32, 9, Muted);
		corrosionSaveStatus.TextAlign = ContentAlignment.MiddleRight;
		saveCorrosion.SetBounds(622, 25, 132, 32);
		saveCorrosion.Text = "保存为默认规则";
		saveCorrosion.Click += SaveRunDefaults;
		page.Controls.Add(saveCorrosion);

		var settings = Card(page, 28, 78, 726, 284);
		UiLabel(settings, "启用自动腐蚀", 18, 15, 124, 26, 11, Ink, true);
		corrosion.SetBounds(147, 15, 50, 26);
		corrosion.WaveSize = 0;
		corrosion.BackColor = Color.White;
		settings.Controls.Add(corrosion);
		UiLabel(settings, "仅用背包装备。跳过有锁定提示、已穿戴或未认清的物品。", 230, 17, 475, 24, 9, Muted);
		UiLabel(settings, "装备类型", 18, 65, 100, 26, 10, Ink, true);
		string[] kinds = { "武器（含副手）", "防具", "饰品" };
		for (int i = 0; i < kinds.Length; i++)
			corrosionKinds[i] = CorrosionChoice(settings, kinds[i], 146 + i * 186, 62, 178, true, Accent);
		UiLabel(settings, "允许消耗", 18, 110, 100, 26, 10, Ink, true);
		for (int i = 0; i < corrosionGrades.Length; i++)
			corrosionGrades[i] = CorrosionChoice(settings, GradeCaption(i), 146 + i % 5 * 111,
				107 + i / 5 * 36, 110, i == 0, i < palette.Length ? palette[i] : Accent);
		UiLabel(settings, "执行顺序", 18, 197, 100, 26, 10, Ink, true);
		corrosionFirst.Text = "优先腐蚀";
		corrosionFirst.SetBounds(147, 194, 154, 30);
		corrosionFirst.Checked = true;
		corrosionLeftovers.Text = "只腐蚀合成剩余";
		corrosionLeftovers.SetBounds(333, 194, 256, 30);
		settings.Controls.Add(corrosionFirst);
		settings.Controls.Add(corrosionLeftovers);
		corrosionHint = UiLabel(settings, "", 18, 238, 690, 32, 9, Muted);
		corrosion.CheckedChanged += delegate { CorrosionEdited(); };
		corrosionLeftovers.CheckedChanged += delegate { CorrosionEdited(); };

		var report = Card(page, 28, 378, 726, 218);
		UiLabel(report, "本次腐蚀", 18, 14, 128, 25, 11, Ink, true);
		corrosionTotal = UiLabel(report, "", 140, 15, 566, 24, 10, Ink);
		for (int i = 0; i < corrosionRows.Length; i++)
		{
			int x = 18 + i % 5 * 140, y = 56 + i / 5 * 63;
			UiLabel(report, GradeCaption(i), x, y, 132, 20, 9, Muted);
			corrosionRows[i] = UiLabel(report, "", x, y + 21, 136, 27, 10, Ink);
		}
		UiLabel(report, "每档显示已消耗件数和污染度。只累计核实批次的预览值，关卡涨值不计入。", 18, 185, 694, 24, 9, Muted);
		corrosionTask = UiLabel(page, "", 30, 608, 724, 32, 9, Ink);
		UiLabel(page, "F9 暂停后可调整。F8 使用本次选择，保存后下次启动沿用总览和腐蚀规则。", 30, 648, 724, 26, 9, Muted);
	}

	private static string GradeCaption(int i)
	{
		return i == 0 ? "普通（白）" : Recognition.GradeName((Grade)(i + 1)).Replace("级", "");
	}

	private Checkbox CorrosionChoice(Control parent, string text, int x, int y, int width, bool selected, Color tint)
	{
		var choice = new Checkbox { Text = text, Checked = selected, AutoSizeMode = AntdUI.TAutoSize.None,
			Fill = tint, BackColor = Color.White, Font = new Font("Microsoft YaHei UI", 9) };
		choice.SetBounds(x, y, width, 30);
		parent.Controls.Add(choice);
		choice.CheckedChanged += delegate { CorrosionEdited(); };
		return choice;
	}

	private void CorrosionEdited()
	{
		if (!dashboardReady) return;
		session.NextAccessoryCheckUtc = DateTime.MinValue;
		ConfigurationChanged(this, EventArgs.Empty);
		RefreshControls();
	}

	private CorrosionRules SelectedCorrosion()
	{
		return new CorrosionRules(corrosion.Checked, corrosionGrades.Select(v => v.Checked).ToArray(),
			corrosionKinds.Select(v => v.Checked).ToArray(), corrosionLeftovers.Checked);
	}

	private bool ValidCorrosionSelection()
	{
		return !corrosion.Checked || (corrosionGrades.Any(v => v.Checked) && corrosionKinds.Any(v => v.Checked));
	}

	private void ApplyCorrosion(CorrosionRules rules)
	{
		for (int i = 0; i < corrosionGrades.Length; i++) corrosionGrades[i].Checked = rules.Grades[i];
		for (int i = 0; i < corrosionKinds.Length; i++) corrosionKinds[i].Checked = rules.Kinds[i];
		corrosionFirst.Checked = !rules.Leftovers;
		corrosionLeftovers.Checked = rules.Leftovers;
		corrosion.Checked = rules.Enabled;
		RefreshControls();
	}

	private void RefreshCorrosionControls(CorrosionRules rules)
	{
		foreach (var item in corrosionKinds.Concat(corrosionGrades)) item.Enabled = !busy;
		corrosionFirst.Enabled = corrosionLeftovers.Enabled = !busy;
		corrosionSummary.Text = "自动腐蚀 · " + (!rules.Enabled ? "关闭" : !ValidCorrosionSelection() ? "待设置" :
			(rules.Leftovers ? "仅余料" : "优先") + " · " + rules.Grades.Count(x => x) + " 档");
		corrosionHint.Text = !ValidCorrosionSelection() ? "至少选择一个品质和一种装备类型，才能开始挂机。" :
			rules.Leftovers ? "只处理本轮合成没凑满 9 件而退回的装备，未开启对应合成的品质会保留。" :
			!rules.Kinds[0] && !rules.Kinds[1] ? "选中的饰品品质暂停自动合成，其他装备的合成规则不变。" :
			"武器与防具共用自动填充。勾选任一类后，该品质的武器和防具都会暂停合成。";
		RefreshDefaults();
	}

	private void RefreshCorrosionStatistics()
	{
		if (corrosionTotal == null) return;
		corrosionTotal.Text = "已核实 " + session.Corroded + " 件     污染度 +" + session.CorrosionGain.Sum() +
			"     未核实 " + session.UnverifiedCorrosionCount + " 批";
		for (int i = 0; i < corrosionRows.Length; i++)
			corrosionRows[i].Text = session.CorrosionCounts[i] + " 件   +" + session.CorrosionGain[i];
		corrosionTask.Text = status.Text;
	}
}

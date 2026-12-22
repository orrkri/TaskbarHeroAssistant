using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using AntdUI;

internal sealed partial class AssistantV2 : Form
{
	private enum WorkKind
	{
		Run,
		Preview,
		BackgroundCheck
	}

	private readonly AntdUI.Button overviewNavigation = new AntdUI.Button();

	private readonly AntdUI.Button analyticsNavigation = new AntdUI.Button();

	private readonly AntdUI.Button refreshAnalytics = new AntdUI.Button();

	private System.Windows.Forms.Panel dashboardPage;

	private System.Windows.Forms.Panel analyticsPage;

	private CombatAnalyticsPanel combatPanel;

	private AnalyticsService analytics;

	private AnalyticsView displayedAnalytics;

	private DateTime nextAnalyticsUtc;

	private bool analyticsRefreshing;

	private System.Windows.Forms.Label analysisState;

	private System.Windows.Forms.Label analysisUpdated;

	private System.Windows.Forms.Label analysisStage;

	private System.Windows.Forms.Label analysisBag;

	private System.Windows.Forms.Label analysisGold;

	private System.Windows.Forms.Label analysisHint;

	private System.Windows.Forms.Label stageEmpty;

	private System.Windows.Forms.Label equipmentEmpty;

	private DataGridView heroGrid;

	private DataGridView stageGrid;

	private DataGridView equipmentGrid;

	private readonly TextBox status = new TextBox();

	private readonly System.Windows.Forms.Label statistics = new System.Windows.Forms.Label();

	private readonly System.Windows.Forms.Label backgroundStatus = new System.Windows.Forms.Label();

	private readonly AntdUI.Button start = new AntdUI.Button();

	private readonly AntdUI.Button stop = new AntdUI.Button();

	private readonly AntdUI.Button preview = new AntdUI.Button();

	private readonly AntdUI.Button checkBackground = new AntdUI.Button();

	private readonly AntdUI.Button clearSession = new AntdUI.Button();

	private readonly Checkbox[] grades = new Checkbox[9];

	private readonly AntdUI.Switch materials = new AntdUI.Switch();

	private readonly AntdUI.Switch materialSynthesis = new AntdUI.Switch();
	private readonly Checkbox[] materialGrades = new Checkbox[4];
	private readonly System.Windows.Forms.Button saveMaterial = new System.Windows.Forms.Button();
	private readonly System.Windows.Forms.Label materialStatus = new System.Windows.Forms.Label();
	private MaterialSettings materialSettings;
	private string materialPath;

	private readonly AntdUI.Switch accessorySynthesis = new AntdUI.Switch();
	private readonly System.Windows.Forms.Button saveAccessory = new System.Windows.Forms.Button();
	private System.Windows.Forms.Label accessoryStatus;
	private System.Windows.Forms.Label accessoryCraftValue;
	private AccessorySettings accessorySettings;
	private string accessoryPath;

	private readonly AntdUI.Switch chests = new AntdUI.Switch();

	private readonly AntdUI.Switch background = new AntdUI.Switch();

	private readonly AntdUI.Switch corrosion = new AntdUI.Switch();

	private readonly System.Windows.Forms.Button saveDefaults = new System.Windows.Forms.Button();
	private System.Windows.Forms.Label defaultsStatus;
	private System.Windows.Forms.Label corrosionStatus;
	private string defaultsPath;
	private string savedOptions;

	private WorkSession session = new WorkSession();

	private CancellationTokenSource cancel;

	private Thread worker;

	private bool busy;

	private bool keysOk;

	private bool closeWhenFinished;

	private WorkKind workKind;

	private readonly bool autoRun;

	private readonly bool once;

	private int recoveryAttempts;

	private readonly System.Windows.Forms.Timer runtimeTimer = new System.Windows.Forms.Timer();

	private DateTime nextHeartbeatUtc;

	private static readonly Color Canvas = Color.FromArgb(244, 247, 250);

	private static readonly Color Ink = Color.FromArgb(28, 40, 58);

	private static readonly Color Muted = Color.FromArgb(111, 124, 143);

	private static readonly Color Accent = Color.FromArgb(15, 118, 110);

	private static readonly Color Nav = Color.FromArgb(18, 29, 46);

	private readonly AntdUI.Button moveOutside = new AntdUI.Button();

	private readonly AntdUI.Button restoreWindow = new AntdUI.Button();

	private readonly System.Windows.Forms.Label windowLocation = new System.Windows.Forms.Label();

	private readonly System.Windows.Forms.Label windowNote = new System.Windows.Forms.Label();

	private readonly System.Windows.Forms.Label stateText = new System.Windows.Forms.Label();

	private readonly AntdUI.Panel statePill = new AntdUI.Panel();

	private readonly GameWindowPlacement windowPlacement = new GameWindowPlacement(AppDomain.CurrentDomain.BaseDirectory);

	private System.Windows.Forms.Label uptimeValue;

	private System.Windows.Forms.Label chestValue;

	private System.Windows.Forms.Label craftValue;

	private System.Windows.Forms.Label materialCraftValue;

	private System.Windows.Forms.Label storedValue;

	private bool dashboardReady;

	private bool windowMoving;

	private DateTime nextWindowStatusUtc;

	private bool previewMode;

	private bool minimizeOnShow;

	private bool quietStart;

	private TimeSpan lastRunDuration;

	protected override bool ShowWithoutActivation
	{
		get
		{
			return previewMode || quietStart || base.ShowWithoutActivation;
		}
	}

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams style = base.CreateParams;
			if (quietStart) style.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
			return style;
		}
	}

	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		if (quietStart && !minimizeOnShow && Visible && WindowState != FormWindowState.Minimized)
		{
			quietStart = false;
			UpdateStyles();
		}
	}

	private void InitializeAnalyticsPage()
	{
		analyticsPage = new System.Windows.Forms.Panel
		{
			Dock = DockStyle.Fill,
			AutoScroll = true,
			BackColor = Canvas
		};
		analyticsPage.AutoScrollMinSize = new Size(750, 1050);
		UiLabel(analyticsPage, "DPS 与升级分析", 26, 23, 400, 38, 21f, Ink, true, Canvas);
		StyleButton(refreshAnalytics, "刷新数据", 602, 27, 124, 36, false);
		analyticsPage.Controls.Add(refreshAnalytics);
		refreshAnalytics.Click += delegate
		{
			RefreshAnalytics();
		};
		analysisState = UiLabel(analyticsPage, "等待本机存档", 28, 68, 698, 22, 9f, Muted, false, Canvas);
		analysisUpdated = UiLabel(analyticsPage, "", 28, 91, 698, 20, 8f, Muted, false, Canvas);
		AntdUI.Panel panel = Card(analyticsPage, 26, 123, 304, 86);
		UiLabel(panel, "当前关卡", 16, 12, 270, 20, 8.5f, Muted);
		analysisStage = UiLabel(panel, "—", 16, 36, 270, 40, 11.5f, Ink, true);
		AntdUI.Panel panel2 = Card(analyticsPage, 346, 123, 174, 86);
		UiLabel(panel2, "背包  已用 / 已解锁", 16, 12, 144, 20, 8.5f, Muted);
		analysisBag = UiLabel(panel2, "—", 16, 36, 144, 36, 21f, Accent, true);
		AntdUI.Panel panel3 = Card(analyticsPage, 536, 123, 190, 86);
		UiLabel(panel3, "金币净变动 / 小时", 16, 12, 158, 20, 8.5f, Muted);
		analysisGold = UiLabel(panel3, "采样中", 16, 36, 158, 36, 18f, Ink, true);
		AntdUI.Panel panel4 = Card(analyticsPage, 26, 225, 700, 254);
		UiLabel(panel4, "英雄升级", 18, 15, 120, 24, 11f, Ink, true);
		UiLabel(panel4, "按有效上阵区间计算，零收益也计入", 160, 17, 520, 22, 8.5f, Muted);
		heroGrid = AnalysisGrid(panel4, 18, 51, 664, 188, new string[6] { "英雄", "等级", "状态", "经验 / 小时", "下一级约需", "可用技能点" }, new float[6] { 16f, 9f, 13f, 23f, 22f, 17f });
		heroGrid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
		heroGrid.Columns[4].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
		heroGrid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
		AntdUI.Panel panel5 = Card(analyticsPage, 26, 495, 700, 225);
		UiLabel(panel5, "关卡实测", 18, 15, 120, 24, 11f, Ink, true);
		analysisHint = UiLabel(panel5, "至少采样两个区间、满 60 秒后计算速率。", 18, 45, 664, 36, 8.5f, Muted);
		stageGrid = AnalysisGrid(panel5, 18, 85, 664, 122, new string[4] { "关卡", "队伍", "观察时长", "经验 / 人 / 小时" }, new float[4] { 34f, 27f, 15f, 24f });
		stageEmpty = UiLabel(panel5, "进入关卡并等待游戏自动保存后，实测记录会出现在这里。", 28, 140, 640, 26, 9f, Muted);
		AntdUI.Panel panel6 = Card(analyticsPage, 26, 736, 700, 275);
		UiLabel(panel6, "当前穿戴", 18, 15, 300, 24, 11f, Ink, true);
		UiLabel(panel6, "显示存档中的穿戴装备", 350, 17, 330, 22, 8.5f, Muted);
		equipmentGrid = AnalysisGrid(panel6, 18, 51, 664, 206, new string[4] { "英雄", "装备", "品质", "装备等级" }, new float[4] { 19f, 45f, 18f, 18f });
		equipmentEmpty = UiLabel(panel6, "读取存档后显示装备。", 28, 110, 640, 26, 9f, Muted);
		UiLabel(analyticsPage, "升级统计随助手启动重新采样  ·  升级数据来自本机存档", 28, 1023, 698, 20, 8f, Muted, false, Canvas);
		combatPanel = CombatAnalyticsPanel.Install(analyticsPage, heroGrid, !previewMode);
		base.Controls.Add(analyticsPage);
	}

	private static DataGridView AnalysisGrid(Control parent, int x, int y, int width, int height, string[] columns, float[] weights)
	{
		DataGridView dataGridView = new DataGridView();
		dataGridView.ReadOnly = true;
		dataGridView.AllowUserToAddRows = false;
		dataGridView.AllowUserToDeleteRows = false;
		dataGridView.AllowUserToResizeRows = false;
		dataGridView.RowHeadersVisible = false;
		dataGridView.AutoGenerateColumns = false;
		dataGridView.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
		dataGridView.BackgroundColor = Color.White;
		dataGridView.BorderStyle = BorderStyle.None;
		dataGridView.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
		dataGridView.GridColor = Color.FromArgb(237, 241, 246);
		dataGridView.EnableHeadersVisualStyles = false;
		dataGridView.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
		dataGridView.ColumnHeadersHeight = 30;
		dataGridView.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
		dataGridView.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
		dataGridView.MultiSelect = false;
		dataGridView.ScrollBars = ScrollBars.Vertical;
		dataGridView.Font = new Font("Microsoft YaHei UI", 8.5f);
		dataGridView.TabStop = true;
		DataGridView dataGridView2 = dataGridView;
		dataGridView2.SetBounds(x, y, width, height);
		dataGridView2.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
		{
			BackColor = Color.FromArgb(246, 248, 251),
			ForeColor = Muted,
			SelectionBackColor = Color.FromArgb(246, 248, 251),
			Padding = new Padding(4, 0, 0, 0)
		};
		dataGridView2.DefaultCellStyle = new DataGridViewCellStyle
		{
			BackColor = Color.White,
			ForeColor = Ink,
			SelectionBackColor = Color.FromArgb(232, 245, 241),
			SelectionForeColor = Ink,
			Padding = new Padding(4, 0, 4, 0)
		};
		dataGridView2.RowTemplate.Height = 26;
		for (int i = 0; i < columns.Length; i++)
		{
			dataGridView2.Columns.Add(new DataGridViewTextBoxColumn
			{
				HeaderText = columns[i],
				FillWeight = weights[i],
				SortMode = DataGridViewColumnSortMode.NotSortable
			});
		}
		parent.Controls.Add(dataGridView2);
		return dataGridView2;
	}

	private void SwitchAnalyticsPage(bool show)
	{
		corrosionPage.Visible = false;
		dashboardPage.Visible = !show;
		analyticsPage.Visible = show;
		(show ? analyticsPage : dashboardPage).BringToFront();
		combatPanel.SetPageVisible(show);
		overviewNavigation.DefaultBack = (show ? Nav : Color.FromArgb(35, 64, 76));
		analyticsNavigation.DefaultBack = (show ? Color.FromArgb(35, 64, 76) : Nav);
		overviewNavigation.ForeColor = (show ? Color.FromArgb(204, 215, 230) : Color.White);
		analyticsNavigation.ForeColor = (show ? Color.White : Color.FromArgb(204, 215, 230));
		DesktopTheme.Update(this);
	}

	private async void RefreshAnalytics()
	{
		nextAnalyticsUtc = DateTime.UtcNow.AddSeconds(5.0);
		if (analytics == null || analyticsRefreshing || base.IsDisposed || base.Disposing)
		{
			return;
		}
		analyticsRefreshing = true;
		refreshAnalytics.Enabled = false;
		try
		{
			await analytics.RefreshAsync();
			if (!base.IsDisposed && !base.Disposing)
			{
				BindAnalytics(analytics.View);
			}
		}
		finally
		{
			analyticsRefreshing = false;
			if (!base.IsDisposed && !base.Disposing)
			{
				refreshAnalytics.Enabled = true;
			}
		}
	}

	private void BindAnalytics(AnalyticsView view)
	{
		if (object.ReferenceEquals(displayedAnalytics, view))
		{
			return;
		}
		displayedAnalytics = view;
		analysisState.Text = view.State;
		analysisUpdated.Text = (view.UpdatedUtc.HasValue ? ("存档更新 " + view.UpdatedUtc.Value.ToLocalTime().ToString("HH:mm:ss") + "  ·  游戏 " + view.GameVersion + "  ·  本次观察 " + AnalysisDuration(view.ObservedSeconds)) : "每 5 秒检查本机存档");
		analysisStage.Text = ((view.CurrentStageKey > 0) ? view.CurrentStage : "—");
		analysisBag.Text = (view.InventoryKnown ? (view.InventoryUsed + " / " + view.InventoryUnlocked) : "—");
		analysisGold.Text = (view.NetGoldPerHour.HasValue ? view.NetGoldPerHour.Value.ToString("+#,##0;-#,##0;0", CultureInfo.CurrentCulture) : "采样中");
		heroGrid.Rows.Clear();
		foreach (AnalyticsHeroView hero in view.Heroes)
		{
			heroGrid.Rows.Add(hero.Name, hero.Unlocked ? ("Lv." + hero.Level) : "—", (!hero.Unlocked) ? "未解锁" : (hero.Active ? "上阵" : "未上阵"), (!hero.Active) ? "—" : AnalysisNumber(hero.ExperiencePerHour), AnalysisEta(hero.MinutesToLevel), (hero.Unlocked && hero.UnusedSkillPoints.HasValue) ? hero.UnusedSkillPoints.Value.ToString() : "—");
		}
		heroGrid.ClearSelection();
		stageGrid.Rows.Clear();
		foreach (AnalyticsStageView item in from s in view.Stages
			orderby s.ExperiencePerHour.HasValue descending, s.ExperiencePerHour descending
			select s)
		{
			stageGrid.Rows.Add(item.Name, item.Team, AnalysisDuration(item.EffectiveSeconds), AnalysisNumber(item.ExperiencePerHour));
		}
		stageGrid.ClearSelection();
		stageEmpty.Visible = stageGrid.Rows.Count == 0;
		analysisHint.Text = ((view.Stages.Count > 0) ? "按每人经验速度排序；比较时请看队伍和采样时长。换图区间不计入关卡。" : "至少采样两个区间、满 60 秒后计算速率。");
		int firstDisplayedScrollingRowIndex = equipmentGrid.FirstDisplayedScrollingRowIndex;
		equipmentGrid.Rows.Clear();
		foreach (AnalyticsEquipmentView item2 in view.Equipment.Where((AnalyticsEquipmentView e) => e.ItemName != "空"))
		{
			equipmentGrid.Rows.Add(item2.HeroName, item2.ItemName, item2.Grade, item2.Level.HasValue ? item2.Level.Value.ToString() : "—");
		}
		equipmentGrid.ClearSelection();
		equipmentEmpty.Visible = equipmentGrid.Rows.Count == 0;
		if (firstDisplayedScrollingRowIndex >= 0 && firstDisplayedScrollingRowIndex < equipmentGrid.Rows.Count)
		{
			equipmentGrid.FirstDisplayedScrollingRowIndex = firstDisplayedScrollingRowIndex;
		}
		combatPanel.Bind(view, analysisGold, equipmentEmpty, heroGrid, analysisHint);
	}

	private static string AnalysisNumber(double? value)
	{
		if (!value.HasValue)
		{
			return "采样中";
		}
		return value.Value.ToString("N0", CultureInfo.CurrentCulture);
	}

	private static string AnalysisDuration(double seconds)
	{
		if (!(seconds >= 3600.0))
		{
			return string.Format("{0:0}分 {1:0}秒", Math.Floor(seconds / 60.0), seconds % 60.0);
		}
		return string.Format("{0:0}小时 {1:0}分", Math.Floor(seconds / 3600.0), Math.Floor(seconds % 3600.0 / 60.0));
	}

	private static string AnalysisEta(double? minutes)
	{
		return CombatAnalyticsPanel.FormatEta(minutes);
	}

	internal AssistantV2(bool run, bool one, bool renderOnly = false)
		: this(run, one, renderOnly, false)
	{
	}

	private AssistantV2(bool run, bool one, bool renderOnly, bool startMinimized)
	{
		autoRun = run;
		once = one;
		previewMode = renderOnly;
		// The dashboard can create the native window before startup options are applied.
		quietStart = minimizeOnShow = startMinimized;
		InitializeDashboard();
		LoadRunDefaults(previewMode ? null : RunDefaults.LocalPath);
		if (!previewMode)
		{
			analytics = new AnalyticsService(AppDomain.CurrentDomain.BaseDirectory);
		}
		ShowStatus(materialSettings.Enabled ? "已停止。按 F8 开始，材料合成会使用背包和所有仓库。"
			: "已停止。按 F8 开始挂机，按 F9 随时停止。");
		RefreshControls();
		base.FormClosing += delegate(object sender, FormClosingEventArgs e)
		{
			if (busy || windowMoving)
			{
				e.Cancel = true;
				closeWhenFinished = true;
				RequestStop();
				ShowStatus("正在停止，结束后会关闭窗口。");
			}
		};
		base.Shown += delegate
		{
			if (minimizeOnShow)
			{
				// WinForms' initial Minimized state activates the window.
				// Show invisibly without activation, then minimize the same way.
				InputV2.ShowWindow(Handle, 7); // SW_SHOWMINNOACTIVE
				Opacity = 1;
				minimizeOnShow = false;
			}
			if (autoRun && keysOk)
			{
				if (savedOptions == null && recoveryAttempts == 0)
					ShowStatus("默认规则读取失败，未自动开始。请检查运行设置和装备品质。");
				else
					StartWork(WorkKind.Run);
			}
			RefreshAnalytics();
		};
		runtimeTimer.Interval = 1000;
		runtimeTimer.Tick += delegate
		{
			UpdateDashboard();
			if (DateTime.UtcNow >= nextAnalyticsUtc)
			{
				RefreshAnalytics();
			}
			if (busy && workKind == WorkKind.Run)
			{
				TimeSpan timeSpan = DateTime.UtcNow - session.RunningSinceUtc;
				backgroundStatus.Text = "连续运行 " + timeSpan.ToString("hh\\:mm\\:ss") + "\u3000自动恢复 " + session.Recoveries + " 次";
				if (DateTime.UtcNow >= nextHeartbeatUtc)
				{
					nextHeartbeatUtc = DateTime.UtcNow.AddMinutes(1.0);
					AppendRecord("运行心跳：连续 " + (int)timeSpan.TotalSeconds + " 秒；合成 " + session.Crafted + "；材料合成 " + session.MaterialCrafted + "；饰品合成 " + session.AccessoryCrafted + "；入库 " + (session.Stored + session.StoredMaterials) + "；自动恢复 " + session.Recoveries + "；当前 " + status.Text.Replace("\r", " ").Replace("\n", " "));
				}
			}
		};
		runtimeTimer.Start();
		base.FormClosed += delegate
		{
			runtimeTimer.Stop();
			runtimeTimer.Dispose();
			if (analytics != null)
			{
				analytics.Dispose();
			}
		};
	}

	private static void AppendRecord(string message)
	{
		try
		{
			TaskbarHeroRunLog.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "运行记录.txt"), DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz") + "  " + message + Environment.NewLine, Encoding.UTF8);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	private void ConfigurationChanged(object sender, EventArgs e)
	{
		RefreshDefaults();
		if (!busy)
		{
			session.InvalidateBag();
		}
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		if (previewMode)
		{
			keysOk = true;
			RefreshControls();
			return;
		}
		bool flag = InputV2.RegisterHotKey(base.Handle, 2, 16384u, 119u);
		bool flag2 = InputV2.RegisterHotKey(base.Handle, 3, 16384u, 120u);
		keysOk = flag && flag2;
		RefreshControls();
		if (!keysOk)
		{
			ShowStatus("F8 / F9 被占用。请关闭旧连点器或其他助手，再重启本程序。");
		}
	}

	protected override void OnHandleDestroyed(EventArgs e)
	{
		if (!previewMode)
		{
			InputV2.UnregisterHotKey(base.Handle, 2);
		}
		if (!previewMode)
		{
			InputV2.UnregisterHotKey(base.Handle, 3);
		}
		base.OnHandleDestroyed(e);
	}

	protected override void WndProc(ref System.Windows.Forms.Message m)
	{
		if (m.Msg == 786)
		{
			if (m.WParam.ToInt32() == 2 && keysOk)
			{
				Toggle();
			}
			if (m.WParam.ToInt32() == 3)
			{
				RequestStop();
			}
		}
		base.WndProc(ref m);
	}

	private bool[] Allowed()
	{
		var rules = SelectedCorrosion();
		bool[] array = new bool[grades.Length];
		for (int i = 0; i < grades.Length; i++)
		{
			array[i] = grades[i].Checked && !rules.BlocksCraft((Grade)(i + 1), false);
		}
		return array;
	}

	private void UpdateStatistics()
	{
		if (corrosionStatus != null)
			corrosionStatus.Text = "已核实消耗 " + session.Corroded + " 件" +
				(session.UnverifiedCorrosionCount == 0 ? " · 关卡涨值不计件" : " · 另有 " + session.UnverifiedCorrosionCount + " 批未核实");
		RefreshCorrosionStatistics();
		statistics.Text = "装备腐蚀 " + session.Corroded + " 件\u3000·\u3000文字识别 " + session.OcrReads + " 次\u3000·\u3000复用 " + session.CacheHits + " 次\u3000·\u3000自动恢复 " + session.Recoveries + " 次";
		UpdateDashboard();
	}

	private void ShowStatus(string text)
	{
		int num = text.IndexOf("\r\n开箱点击 ", StringComparison.Ordinal);
		status.Text = ((num < 0) ? text : text.Substring(0, num));
		UpdateStatistics();
	}

	private void PostUi(Action update)
	{
		if (base.IsDisposed || base.Disposing || !base.IsHandleCreated)
		{
			return;
		}
		try
		{
			BeginInvoke((Action)delegate
			{
				if (!base.IsDisposed && !base.Disposing)
				{
					update();
				}
			});
		}
		catch (InvalidOperationException)
		{
		}
	}

	private void Display(string text)
	{
		PostUi(delegate
		{
			ShowStatus(text);
		});
	}

	private void RefreshControls()
	{
		if (corrosionGrades[9] == null || grades[8] == null) return;
		var rules = SelectedCorrosion();
		for (int i = 0; i < grades.Length; i++)
		{
			if (grades[i] != null)
			{
				grades[i].Enabled = !busy && !rules.BlocksCraft((Grade)(i + 1), false);
			}
		}
		materials.Enabled = !busy;
		RefreshMaterialControls();
		RefreshAccessoryControls();
		chests.Enabled = !busy;
		background.Enabled = !busy;
		corrosion.Enabled = !busy;
		RefreshCorrosionControls(rules);
		checkBackground.Enabled = !busy && keysOk;
		preview.Enabled = !busy;
		clearSession.Enabled = !busy;
		start.Enabled = keysOk;
		stop.Enabled = busy;
		start.Text = ((!busy) ? "开始挂机  F8" : ((workKind == WorkKind.Run) ? "暂停  F8" : "取消检查  F8"));
		UpdateDashboard();
	}

	private void Toggle()
	{
		if (busy)
		{
			RequestStop();
		}
		else
		{
			StartWork(WorkKind.Run);
		}
	}

	private void RequestStop()
	{
		if (busy && cancel != null)
		{
			cancel.Cancel();
			ShowStatus((workKind == WorkKind.Run) ? "正在暂停，识别缓存和统计会保留。" : "正在取消检查。");
		}
	}

	private void StartWork(WorkKind kind)
	{
		if (busy || windowMoving || (kind != WorkKind.Preview && !keysOk))
		{
			return;
		}
		if (kind == WorkKind.Run && MaterialEdited())
		{
			ShowStatus("请先保存材料合成设置，或恢复原选项后再按 F8。");
			return;
		}
		if (kind == WorkKind.Run && accessorySynthesis.Checked != accessorySettings.Enabled)
		{
			ShowStatus("请先保存饰品设置，或恢复原选项后再按 F8。");
			return;
		}
		string missingAssets = RecognitionAssets.Missing();
		if (missingAssets != null) { ShowStatus(missingAssets); return; }
		bool[] allowed = Allowed();
		bool moveMaterials = materials.Checked;
		bool openChests = chests.Checked;
		bool useBackground = background.Checked;
		var corrosionRules = SelectedCorrosion();
		if (kind == WorkKind.Run && !ValidCorrosionSelection())
		{
			ShowCorrosionPage();
			ShowStatus("请先选择腐蚀品质和类型，或关闭自动腐蚀。");
			return;
		}
		string watchOptions = kind == WorkKind.Run && useBackground && !once && !previewMode
			? CurrentOptions() : null;
		int attempts = recoveryAttempts;
		recoveryAttempts = 0;
		if (kind == WorkKind.BackgroundCheck)
		{
			session.BackgroundVerified = false;
			backgroundStatus.Text = "正在检测；F8 或 F9 可取消。";
			useBackground = true;
		}
		WorkSession currentSession = session;
		if (kind == WorkKind.Run)
		{
			currentSession.MaterialGrades = materialSettings.Allowed();
			currentSession.Corrosion = corrosionRules;
			currentSession.AccessoryEnabled = accessorySettings.Enabled;
			currentSession.RunningSinceUtc = DateTime.UtcNow;
			nextHeartbeatUtc = DateTime.UtcNow.AddMinutes(1.0);
			AppendRecord("连续挂机启动；可恢复故障将自动处理，F9停止。");
		}
		CancellationTokenSource source = new CancellationTokenSource();
		cancel = source;
		busy = true;
		workKind = kind;
		RefreshControls();
		ShowStatus((kind == WorkKind.Run) ? "正在继续本次任务…" : "正在检查游戏画面…");
		worker = new Thread((ThreadStart)delegate
		{
			bool flag = false;
			string text;
			try
			{
				GameRobot gameRobot = new GameRobot(allowed, moveMaterials, source.Token, Display, currentSession, useBackground, openChests);
				if (kind == WorkKind.Preview)
				{
					text = gameRobot.Preview();
				}
				else if (kind == WorkKind.BackgroundCheck)
				{
					text = gameRobot.CheckBackground();
					source.Token.ThrowIfCancellationRequested();
					flag = true;
					text += "\r\n检测已结束，按 F8 开始挂机。";
				}
				else
				{
					RecoveryLoop.Run(delegate
					{
						if (watchOptions != null && currentSession.Watch == null)
						{
							try
							{
								string game = SessionWatch.GameKey();
								if (game != null)
								{
									currentSession.Watch = new SessionWatch(game, watchOptions, attempts, source.Token);
									currentSession.UpdateWatch();
								}
							}
							catch (Exception error)
							{
								watchOptions = null;
								AppendRecord("本轮未能启用崩溃守护，后台挂机继续。" + error.Message);
							}
						}
						new GameRobot(allowed, moveMaterials, source.Token, Display, currentSession, useBackground, openChests).Run(once);
					}, delegate(Exception ex4, int failures, int delay)
					{
						currentSession.Recoveries++;
						string message = "自动恢复 " + currentSession.Recoveries + "：" + ex4.Message.Replace("已暂停", "等待恢复").Replace("已停止", "等待恢复") + " " + delay / 1000 + "秒后重新检查。";
						Display(message);
						AppendRecord(message);
					}, delegate(int delay)
					{
						if (source.Token.WaitHandle.WaitOne(delay))
						{
							source.Token.ThrowIfCancellationRequested();
						}
					}, source.Token);
					text = "本轮完成。F8 可继续，识别缓存和统计已保留。";
				}
			}
			catch (OperationCanceledException)
			{
				text = ((kind == WorkKind.Run) ? "已暂停。F8 继续，识别缓存和统计已保留。" : "检查已取消。");
				AppendRecord("收到停止指令。" + text);
			}
			catch (Exception error)
			{
				text = ((kind == WorkKind.Run) ? "已暂停：" : "检查未通过：") + FrameCapture.ErrorDetail(error);
				try
				{
					TaskbarHeroRunLog.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "运行记录.txt"), DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz") + "  " + text + Environment.NewLine, Encoding.UTF8);
				}
				catch (IOException)
				{
				}
				catch (UnauthorizedAccessException)
				{
				}
			}
			// Normal completion and handled faults disarm the observer. A process
			// fault must leave its last stop and pending-operation state intact.
			if (currentSession.Watch != null)
			{
				currentSession.Watch.Dispose();
				currentSession.Watch = null;
			}
			bool passed = flag && !source.IsCancellationRequested;
			string completedText = text;
			PostUi(delegate
			{
				if (kind == WorkKind.BackgroundCheck)
				{
					currentSession.BackgroundVerified = passed;
					backgroundStatus.Text = (passed ? "后台检测通过。窗口可被遮挡，请勿最小化。" : "检测未通过，请查看下方原因；没有切换到前台输入。");
				}
				if (currentSession.RunningSinceUtc != DateTime.MinValue)
				{
					lastRunDuration = DateTime.UtcNow - currentSession.RunningSinceUtc;
				}
				busy = false;
				worker = null;
				cancel = null;
				source.Dispose();
				RefreshControls();
				ShowStatus(completedText);
				if (closeWhenFinished)
				{
					Close();
				}
			});
		});
		worker.IsBackground = true;
		worker.SetApartmentState(ApartmentState.MTA);
		worker.Start();
	}

	[STAThread]
	private static void Main(string[] args)
	{
		GameVision.SetProcessDpiAwarenessContext(new IntPtr(-4));
		Config.Animation = false;
		Config.Mode = TMode.Light;
		int num = Array.IndexOf(args, "--ui-preview");
		if (num >= 0 && num + 1 < args.Length)
		{
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			using (AssistantV2 assistantV = new AssistantV2(false, false, true))
			{
				assistantV.ShowInTaskbar = false;
				assistantV.StartPosition = FormStartPosition.Manual;
				assistantV.Location = new Point(-30000, -30000);
				assistantV.Show();
				assistantV.PerformLayout();
				Application.DoEvents();
				using (Bitmap bitmap = new Bitmap(assistantV.Width, assistantV.Height))
				{
					assistantV.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
					bitmap.Save(Path.GetFullPath(args[num + 1]), ImageFormat.Png);
				}
				assistantV.Close();
				return;
			}
		}
		bool recovering = Array.IndexOf(args, SessionWatch.Resume) >= 0;
		if (recovering)
		{
			int attempts;
			if (args.Length != 4 || args[0] != SessionWatch.Resume || !SessionWatch.ValidOptions(args[2]) ||
				!int.TryParse(args[3], out attempts) || attempts < 1 || attempts > SessionWatch.Limit) return;
			try { if (args[1] != SessionWatch.GameKey()) return; }
			catch (Exception error) { AppendRecord("无法核对原游戏，取消自动恢复。" + error.Message); return; }
		}
		bool createdNew;
		using (new Mutex(true, "Local\\TaskbarHeroVisionAssistant", out createdNew))
		{
			if (!createdNew)
			{
				if (recovering) return;
				MessageBox.Show("挂机助手已经打开，请先关闭另一份助手。", "TaskbarHero 挂机助手");
				return;
			}
			GameVision.SetProcessDpiAwarenessContext(new IntPtr(-4));
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			bool single = Array.IndexOf(args, "--once") >= 0;
			AssistantV2 assistantV2 = new AssistantV2(recovering || single || Array.IndexOf(args, "--run") >= 0,
				single, false, recovering || Array.IndexOf(args, "--start-minimized") >= 0);
			assistantV2.ApplyResumeOptions(args);
			Application.Run(assistantV2);
		}
	}

	private void InitializeDashboard()
	{
		SuspendLayout();
		Text = "TaskbarHero 挂机助手";
		Font = new Font("Microsoft YaHei UI", 9.5f);
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		base.ClientSize = new Size(920, 724);
		MinimumSize = new Size(850, 700);
		base.FormBorderStyle = FormBorderStyle.Sizable;
		base.MaximizeBox = true;
		base.StartPosition = FormStartPosition.CenterScreen;
		BackColor = Canvas;
		try
		{
			base.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
		}
		catch (ArgumentException)
		{
		}
		System.Windows.Forms.Panel panel = new System.Windows.Forms.Panel();
		panel.BackColor = Nav;
		panel.Dock = DockStyle.Left;
		panel.Width = 170;
		System.Windows.Forms.Panel panel2 = panel;
		base.Controls.Add(panel2);
		UiLabel(panel2, "TBH", 20, 23, 130, 36, 22f, Color.White, true, Nav);
		UiLabel(panel2, "挂机助手", 20, 63, 130, 25, 12f, Color.White, true, Nav);
		UiLabel(panel2, "后台运行 · 自动恢复", 20, 94, 136, 22, 8.5f, Color.FromArgb(151, 169, 191), false, Nav);
		statePill.SetBounds(20, 132, 130, 30);
		statePill.Radius = 8;
		statePill.Back = Color.FromArgb(38, 50, 71);
		statePill.BackColor = Nav;
		panel2.Controls.Add(statePill);
		stateText.SetBounds(12, 4, 110, 22);
		stateText.Font = new Font(Font.FontFamily, 9f, FontStyle.Bold);
		stateText.TextAlign = ContentAlignment.MiddleLeft;
		stateText.BackColor = Color.Transparent;
		statePill.Controls.Add(stateText);
		StyleButton(start, "开始挂机  F8", 20, 184, 130, 44, true);
		panel2.Controls.Add(start);
		start.Click += delegate
		{
			Toggle();
		};
		StyleNavButton(stop, "停止  F9", 20, 238, 130, 38);
		stop.ForeColor = Color.FromArgb(255, 184, 184);
		panel2.Controls.Add(stop);
		stop.Click += delegate
		{
			RequestStop();
		};
		StyleNavButton(overviewNavigation, "挂机总览", 16, 292, 138, 38);
		panel2.Controls.Add(overviewNavigation);
		overviewNavigation.Click += delegate
		{
			SwitchAnalyticsPage(false);
		};
		StyleNavButton(analyticsNavigation, "DPS 与升级分析", 16, 336, 138, 38);
		StyleNavButton(corrosionNavigation, "自动腐蚀", 16, 380, 138, 38);
		panel2.Controls.Add(corrosionNavigation);
		corrosionNavigation.Click += delegate { ShowCorrosionPage(); };
		panel2.Controls.Add(analyticsNavigation);
		analyticsNavigation.Click += delegate
		{
			SwitchAnalyticsPage(true);
			RefreshAnalytics();
		};
		UiLabel(panel2, "检查与维护", 20, 394, 130, 20, 8.5f, Color.FromArgb(119, 139, 165), false, Nav);
		StyleNavButton(preview, "检查游戏画面", 16, 420, 138, 34);
		panel2.Controls.Add(preview);
		preview.Click += delegate
		{
			StartWork(WorkKind.Preview);
		};
		StyleNavButton(checkBackground, "检测后台兼容", 16, 458, 138, 34);
		panel2.Controls.Add(checkBackground);
		checkBackground.Click += delegate
		{
			StartWork(WorkKind.BackgroundCheck);
		};
		AntdUI.Button button = new AntdUI.Button();
		StyleNavButton(button, "打开运行记录", 16, 496, 138, 34);
		panel2.Controls.Add(button);
		button.Click += delegate
		{
			string text2 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "运行记录.txt");
			if (File.Exists(text2))
			{
				Process.Start(new ProcessStartInfo(text2)
				{
					UseShellExecute = true
				});
			}
			else
			{
				ShowStatus("暂无运行记录，启动任务后会自动生成。");
			}
		};
		StyleNavButton(clearSession, "清空本次统计", 16, 534, 138, 34);
		panel2.Controls.Add(clearSession);
		clearSession.Click += delegate
		{
			if (!busy)
			{
				session = new WorkSession
				{
					Window = session.Window,
					AwaitingReconnect = session.AwaitingReconnect,
					PendingCraft = session.PendingCraft,
					MaterialModePending = session.MaterialModePending,
					AccessoryModePending = session.AccessoryModePending,
					CubeReturnPending = session.CubeReturnPending,
					PendingCorrosion = session.PendingCorrosion,
					UnverifiedCorrosionBatches = session.UnverifiedCorrosionBatches,
					CorrosionRetryAfterUtc = session.CorrosionRetryAfterUtc
				};
				ShowStatus("本次识别缓存和统计已清空。未完成的操作仍会继续核对。");
				RefreshControls();
			}
		};
		System.Windows.Forms.Label label = UiLabel(panel2, "F8  开始 / 暂停\nF9  随时停止", 20, 649, 136, 48, 8.5f, Color.FromArgb(151, 169, 191), false, Nav);
		label.Dock = DockStyle.Bottom;
		label.Height = 68;
		label.Padding = new Padding(20, 4, 0, 0);
		System.Windows.Forms.Panel panel3 = new System.Windows.Forms.Panel();
		panel3.Dock = DockStyle.Fill;
		panel3.AutoScroll = true;
		panel3.BackColor = Canvas;
		System.Windows.Forms.Panel panel4 = (dashboardPage = panel3);
		panel4.AutoScrollMinSize = new Size(730, 940);
		base.Controls.Add(panel4);
		panel4.BringToFront();
		UiLabel(panel4, "挂机总览", 26, 23, 350, 38, 21f, Ink, true, Canvas);
		UiLabel(panel4, "装备合成和腐蚀只用背包", 176, 36, 215, 23, 9.5f, Muted, false, Canvas);
		defaultsStatus = UiLabel(panel4, "", 400, 26, 180, 32, 8.5f, Muted, false, Canvas);
		defaultsStatus.TextAlign = ContentAlignment.MiddleRight;
		saveDefaults.Text = "保存为默认规则";
		saveDefaults.SetBounds(596, 26, 130, 32);
		saveDefaults.Click += SaveRunDefaults;
		panel4.Controls.Add(saveDefaults);
		uptimeValue = Metric(panel4, "连续运行", 26, "00:00:00", Accent);
		uptimeValue.Font = new Font("Segoe UI", 20f, FontStyle.Bold);
		chestValue = Metric(panel4, "开箱点击", 204, "0", Ink);
		craftValue = Metric(panel4, "装备合成", 382, "0", Ink);
		materialCraftValue = Metric(panel4, "材料合成", 560, "0", Ink);
		storedValue = Metric(panel4, "确认入库", 560, "0", Ink);
		AntdUI.Panel panel5 = Card(panel4, 26, 200, 338, 306);
		UiLabel(panel5, "运行设置", 18, 15, 300, 25, 11f, Ink, true);
		AddSwitch(panel5, chests, "自动开箱", "空位不足时先整理，再继续开箱", 59, true);
		AddSwitch(panel5, materials, "材料自动入库", "识别为材料后才转移", 117, true);
		AddSwitch(panel5, background, "后台操作", "不占用系统鼠标", 175, true);
		corrosionSummary = UiLabel(panel5, "自动腐蚀 · 已关闭", 18, 191, 215, 23, 10f, Ink);
		corrosionStatus = UiLabel(panel5, "", 18, 216, 300, 21, 8f, Muted);
		editCorrosion.Text = "设置";
		editCorrosion.SetBounds(254, 189, 64, 28);
		editCorrosion.Click += delegate { ShowCorrosionPage(); };
		panel5.Controls.Add(editCorrosion);
		AntdUI.Panel panel6 = Card(panel4, 380, 200, 346, 306);
		UiLabel(panel6, "装备合成品质", 18, 15, 300, 25, 11f, Ink, true);
		UiLabel(panel6, "只消耗背包中勾选品质的装备", 18, 45, 308, 22, 8.5f, Muted);
		Color[] array = new Color[9]
		{
			Color.FromArgb(111, 124, 143),
			Color.FromArgb(62, 143, 93),
			Color.FromArgb(60, 115, 208),
			Color.FromArgb(175, 120, 29),
			Color.FromArgb(192, 71, 89),
			Color.FromArgb(139, 81, 180),
			Color.FromArgb(177, 85, 151),
			Color.FromArgb(66, 144, 164),
			Color.FromArgb(165, 127, 61)
		};
		bool[] array2 = Recognition.DefaultGrades();
		for (int num = 0; num < grades.Length; num++)
		{
			string text = ((num == 0) ? "普通（白）" : Recognition.GradeName((Grade)(num + 1)).Replace("级", ""));
			grades[num] = new Checkbox
			{
				Text = text,
				Checked = (num < array2.Length && array2[num]),
				Fill = array[num],
				ForeColor = Ink,
				BackColor = Color.White,
				AutoSizeMode = TAutoSize.None
			};
			grades[num].SetBounds(18 + num % 3 * 102, 83 + num / 3 * 44, 98, 32);
			grades[num].CheckedChanged += delegate
			{
				ConfigurationChanged(this, EventArgs.Empty);
			};
			panel6.Controls.Add(grades[num]);
		}
		UiLabel(panel6, "优先腐蚀的装备品质暂停合成，保留勾选", 18, 191, 310, 21, 8.5f, Muted);
		UiLabel(panel6, "勾选传奇及以上会消耗该品质，宇宙除外", 18, 216, 310, 21, 8.5f, Muted);
		AddMaterialControls(Card(panel4, 26, 920, 700, 98), array);
		AddAccessoryControls(Card(panel4, 26, 1030, 700, 72));
		WarehouseSettings.AddControls(Card(panel4, 26, 522, 700, 124), materials, ConfigurationChanged);
		AntdUI.Panel panel7 = Card(panel4, 26, 662, 700, 112);
		UiLabel(panel7, "游戏窗口", 18, 15, 100, 24, 11f, Ink, true);
		windowLocation.SetBounds(114, 18, 200, 22);
		windowLocation.Font = new Font(Font.FontFamily, 9f, FontStyle.Bold);
		windowLocation.ForeColor = Accent;
		windowLocation.BackColor = Color.White;
		panel7.Controls.Add(windowLocation);
		windowNote.SetBounds(18, 48, 300, 44);
		windowNote.Font = new Font(Font.FontFamily, 8.5f);
		windowNote.ForeColor = Muted;
		windowNote.BackColor = Color.White;
		windowNote.Text = "把桌面留给学习，游戏保持后台运行。\n移回时恢复之前的位置。";
		panel7.Controls.Add(windowNote);
		StyleButton(moveOutside, "移出屏幕", 336, 41, 156, 42, true);
		panel7.Controls.Add(moveOutside);
		StyleButton(restoreWindow, "移回屏幕", 506, 41, 174, 42, false);
		panel7.Controls.Add(restoreWindow);
		moveOutside.Click += delegate
		{
			MoveGameWindow(true);
		};
		restoreWindow.Click += delegate
		{
			MoveGameWindow(false);
		};
		AntdUI.Panel panel8 = Card(panel4, 26, 790, 700, 112);
		UiLabel(panel8, "当前任务", 18, 13, 120, 22, 10.5f, Ink, true);
		backgroundStatus.SetBounds(140, 14, 535, 22);
		backgroundStatus.TextAlign = ContentAlignment.MiddleRight;
		backgroundStatus.ForeColor = Muted;
		backgroundStatus.BackColor = Color.White;
		backgroundStatus.Font = new Font(Font.FontFamily, 8.5f);
		panel8.Controls.Add(backgroundStatus);
		status.SetBounds(18, 42, 664, 39);
		status.Multiline = true;
		status.ReadOnly = true;
		status.ScrollBars = ScrollBars.Vertical;
		status.BackColor = Color.White;
		status.ForeColor = Ink;
		status.BorderStyle = BorderStyle.None;
		status.TabStop = false;
		panel8.Controls.Add(status);
		statistics.SetBounds(18, 86, 664, 19);
		statistics.BackColor = Color.White;
		statistics.ForeColor = Muted;
		statistics.Font = new Font(Font.FontFamily, 8f);
		panel8.Controls.Add(statistics);
		UiLabel(panel4, "F9 可随时停止  ·  游戏窗口保持非最小化", 28, 908, 650, 18, 8f, Muted, false, Canvas);
		InitializeCorrosionPage(array);
		InitializeAnalyticsPage();
		SwitchAnalyticsPage(false);
		dashboardReady = true;
		UpdateWindowStatus();
		ResumeLayout(true);
		DesktopTheme.Apply(this);
		BindAnalytics(AnalyticsView.Empty("等待本机存档"));
	}

	private void AddAccessoryControls(Control card)
	{
		UiLabel(card, "饰品自动合成", 18, 11, 114, 25, 11f, Ink, true);
		accessorySynthesis.SetBounds(136, 10, 50, 25);
		accessorySynthesis.WaveSize = 0;
		accessorySynthesis.BackColor = Color.White;
		card.Controls.Add(accessorySynthesis);
		accessoryCraftValue = UiLabel(card, "", 206, 13, 207, 22, 9f, Muted);
		UiLabel(card, "只消耗背包中普通、罕见、稀有饰品，保留传奇及以上", 18, 42, 398, 22, 9f, Ink);
		accessoryStatus = UiLabel(card, "", 424, 20, 116, 32, 8.5f, Muted);
		accessoryStatus.TextAlign = ContentAlignment.MiddleRight;
		saveAccessory.Text = "保存饰品设置";
		saveAccessory.SetBounds(556, 20, 126, 32);
		card.Controls.Add(saveAccessory);
		LoadAccessorySettings(previewMode ? null : AccessorySettings.LocalPath);
		accessorySynthesis.CheckedChanged += delegate { RefreshAccessoryControls(); };
		saveAccessory.Click += delegate
		{
			if (busy || accessoryPath == null) return;
			try { accessorySettings.Save(accessoryPath, accessorySynthesis.Checked); }
			catch (IOException) { accessoryStatus.Text = "写入失败，未保存"; return; }
			catch (UnauthorizedAccessException) { accessoryStatus.Text = "无写入权限，未保存"; return; }
			session.NextAccessoryCheckUtc = DateTime.MinValue;
			ConfigurationChanged(this, EventArgs.Empty);
			RefreshAccessoryControls();
			ShowStatus(accessorySettings.Enabled ? "已保存。下次开始时，背包饰品将自动合成到传奇。"
				: "已保存。饰品自动合成已关闭。");
		};
	}

	private void LoadAccessorySettings(string path)
	{
		accessoryPath = path;
		accessorySettings = AccessorySettings.Load(path);
		accessorySynthesis.Checked = accessorySettings.Enabled;
		RefreshAccessoryControls();
	}

	private void RefreshAccessoryControls()
	{
		if (accessorySettings == null) return;
		accessorySynthesis.Enabled = !busy;
		bool edited = accessorySynthesis.Checked != accessorySettings.Enabled;
		saveAccessory.Enabled = !busy && accessoryPath != null && (edited || accessorySettings.Unreadable);
		accessoryStatus.Text = edited ? "改动尚未保存" : accessorySettings.Unreadable ? "配置无效，已关闭" :
			accessorySettings.Enabled ? "已开启" : "已关闭";
	}

	private void AddMaterialControls(Control card, Color[] colors)
	{
		UiLabel(card, "材料自动合成", 18, 16, 114, 25, 11f, Ink, true);
		materialSynthesis.SetBounds(136, 15, 50, 25);
		materialSynthesis.WaveSize = 0;
		materialSynthesis.BackColor = Color.White;
		card.Controls.Add(materialSynthesis);
		UiLabel(card, "会消耗背包和所有仓库中勾选品质的材料，保留不朽及以上", 206, 19, 483, 22, 9f, Ink);
		for (int i = 0; i < materialGrades.Length; i++)
		{
			var check = new Checkbox { Text = Recognition.GradeName((Grade)(i + 1)).Replace("级", ""),
				Fill = colors[i], BackColor = Color.White, AutoSizeMode = TAutoSize.None };
			check.SetBounds(18 + 85 * i, 51, 82, 32);
			materialGrades[i] = check;
			card.Controls.Add(check);
		}
		materialStatus.TextAlign = ContentAlignment.MiddleRight;
		materialStatus.AutoEllipsis = true;
		materialStatus.Font = new Font(Font.FontFamily, 8.5f);
		materialStatus.SetBounds(360, 51, 180, 32);
		card.Controls.Add(materialStatus);
		saveMaterial.Text = "保存合成设置";
		saveMaterial.SetBounds(556, 51, 126, 32);
		card.Controls.Add(saveMaterial);
		LoadMaterialSettings(previewMode ? null : MaterialSettings.LocalPath);
		materialSynthesis.CheckedChanged += delegate { RefreshMaterialControls(); };
		foreach (var item in materialGrades) item.CheckedChanged += delegate { RefreshMaterialControls(); };
		saveMaterial.Click += delegate
		{
			if (busy || materialPath == null) return;
			try { materialSettings.Save(materialPath, materialSynthesis.Checked, MaterialBits()); }
			catch (IOException) { materialStatus.Text = "写入失败，设置未保存"; return; }
			catch (UnauthorizedAccessException) { materialStatus.Text = "无写入权限，设置未保存"; return; }
			session.NextMaterialCheckUtc = DateTime.MinValue;
			ConfigurationChanged(this, EventArgs.Empty);
			RefreshMaterialControls();
			ShowStatus(materialSettings.Enabled ? "已保存。下次开始时，材料合成会使用背包和所有仓库。"
				: "已保存。材料自动合成已关闭，材料入库规则不变。");
		};
	}

	private void LoadMaterialSettings(string path)
	{
		materialPath = path;
		materialSettings = MaterialSettings.Load(path);
		materialSynthesis.Checked = materialSettings.Enabled;
		for (int i = 0; i < materialGrades.Length; i++)
			materialGrades[i].Checked = materialSettings.Grades[i] == '1';
		RefreshMaterialControls();
	}

	private string MaterialBits()
	{
		return new string(materialGrades.Select(g => g.Checked ? '1' : '0').ToArray());
	}

	private bool MaterialEdited()
	{
		return materialSynthesis.Checked != materialSettings.Enabled || MaterialBits() != materialSettings.Grades;
	}

	private void RefreshMaterialControls()
	{
		if (materialSettings == null) return;
		materialSynthesis.Enabled = !busy;
		foreach (var item in materialGrades) item.Enabled = !busy && materialSynthesis.Checked;
		bool invalid = materialSynthesis.Checked && MaterialBits() == "0000";
		bool edited = MaterialEdited();
		saveMaterial.Enabled = !busy && materialPath != null && !invalid && (edited || materialSettings.Unreadable);
		materialStatus.Text = invalid ? "请至少勾选一种品质" : edited ? "改动尚未保存" :
			materialSettings.Unreadable ? "配置无效，已关闭" : materialSettings.Enabled ? "已开启" : "已关闭";
	}

	private static System.Windows.Forms.Label UiLabel(Control parent, string text, int x, int y, int w, int h, float size, Color color, bool bold = false, Color? back = null)
	{
		System.Windows.Forms.Label label = new System.Windows.Forms.Label();
		label.Text = text;
		label.ForeColor = color;
		label.BackColor = back ?? Color.White;
		label.Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
		label.AutoEllipsis = true;
		System.Windows.Forms.Label label2 = label;
		label2.SetBounds(x, y, w, h);
		parent.Controls.Add(label2);
		return label2;
	}

	private static AntdUI.Panel Card(Control parent, int x, int y, int w, int h)
	{
		AntdUI.Panel panel = new AntdUI.Panel();
		panel.Radius = 12;
		panel.Back = Color.White;
		panel.BackColor = Canvas;
		panel.BorderWidth = 1f;
		panel.BorderColor = Color.FromArgb(228, 234, 241);
		AntdUI.Panel panel2 = panel;
		panel2.SetBounds(x, y, w, h);
		parent.Controls.Add(panel2);
		return panel2;
	}

	private static System.Windows.Forms.Label Metric(Control parent, string title, int x, string value, Color color)
	{
		AntdUI.Panel panel = Card(parent, x, 101, 166, 82);
		UiLabel(panel, title, 17, 12, 135, 20, 8.5f, Muted);
		return UiLabel(panel, value, 16, 34, 140, 38, 22f, color, true);
	}

	private System.Windows.Forms.Label AddSwitch(Control parent, AntdUI.Switch control, string title, string detail, int y, bool initial)
	{
		UiLabel(parent, title, 18, y, 240, 23, 10f, Ink);
		var description = UiLabel(parent, detail, 18, y + 25, 288, 21, 8f, Muted);
		control.SetBounds(264, y, 54, 27);
		control.BackColor = Color.White;
		control.Fill = Accent;
		control.Checked = initial;
		control.WaveSize = 0;
		control.CheckedChanged += delegate
		{
			ConfigurationChanged(this, EventArgs.Empty);
			RefreshControls();
		};
		parent.Controls.Add(control);
		return description;
	}

	private static void StyleButton(AntdUI.Button button, string text, int x, int y, int w, int h, bool primary)
	{
		button.Text = text;
		button.SetBounds(x, y, w, h);
		button.Radius = 8;
		button.WaveSize = 0;
		button.Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
		button.Type = (primary ? TTypeMini.Primary : TTypeMini.Default);
		button.BackColor = (primary ? Accent : Color.White);
		button.DefaultBack = Color.White;
		button.ForeColor = (primary ? Color.White : Ink);
		button.BorderWidth = ((!primary) ? 1 : 0);
		button.DefaultBorderColor = Color.FromArgb(210, 220, 230);
	}

	private static void StyleNavButton(AntdUI.Button button, string text, int x, int y, int w, int h)
	{
		StyleButton(button, text, x, y, w, h, false);
		button.ColorScheme = TAMode.Dark;
		button.DefaultBack = Nav;
		button.BackColor = Nav;
		button.BorderWidth = 0f;
		button.ForeColor = Color.FromArgb(204, 215, 230);
		button.BackHover = Color.FromArgb(35, 51, 74);
		button.Font = new Font("Microsoft YaHei UI", 9f);
	}

	private void UpdateDashboard()
	{
		if (!dashboardReady)
		{
			DesktopTheme.Update(this);
			return;
		}
		bool flag = busy && workKind == WorkKind.Run;
		bool flag2 = flag && (status.Text.StartsWith("自动恢复") || status.Text.Contains("服务器无响应"));
		stateText.Text = ((!busy) ? "● 已停止" : ((!flag) ? "● 检查中" : (flag2 ? "● 自动恢复" : "● 运行中")));
		stateText.ForeColor = (busy ? Color.FromArgb(157, 235, 211) : Color.FromArgb(187, 201, 219));
		statePill.Back = (busy ? Color.FromArgb(23, 68, 61) : Color.FromArgb(38, 50, 71));
		if (flag2)
		{
			stateText.ForeColor = Color.FromArgb(255, 217, 150);
			statePill.Back = Color.FromArgb(88, 65, 29);
		}
		uptimeValue.Text = ((session.RunningSinceUtc == DateTime.MinValue) ? "00:00:00" : (flag ? (DateTime.UtcNow - session.RunningSinceUtc) : lastRunDuration).ToString("hh\\:mm\\:ss"));
		chestValue.Text = session.Chests.ToString();
		craftValue.Text = session.Crafted.ToString();
		materialCraftValue.Text = session.MaterialCrafted.ToString();
		accessoryCraftValue.Text = "本轮已合成 " + session.AccessoryCrafted + " 次";
		storedValue.Text = (session.Stored + session.StoredMaterials).ToString();
		moveOutside.Enabled = !windowMoving && (!busy || background.Checked);
		restoreWindow.Enabled = !windowMoving && (!busy || background.Checked);
		start.Enabled = keysOk && (busy || !windowMoving);
		if (DateTime.UtcNow >= nextWindowStatusUtc)
		{
			nextWindowStatusUtc = DateTime.UtcNow.AddSeconds(3.0);
			UpdateWindowStatus();
		}
		DesktopTheme.Update(this);
	}

	private void UpdateWindowStatus()
	{
		if (dashboardReady)
		{
			windowLocation.Text = "当前：" + windowPlacement.ReadStatus();
		}
	}

	private async void MoveGameWindow(bool outside)
	{
		if (windowMoving || (busy && !background.Checked))
		{
			return;
		}
		if (outside && !busy)
		{
			background.Checked = true;
		}
		windowMoving = true;
		windowNote.Text = "正在调整游戏窗口位置…";
		windowNote.ForeColor = Muted;
		UpdateDashboard();
		try
		{
			int num = default(int);
			int num2 = num;
			try
			{
				string message = await Task.Run(() => (!outside) ? windowPlacement.Restore() : windowPlacement.MoveOutside());
				windowNote.Text = message;
				windowNote.ForeColor = Accent;
			}
			catch (Exception ex)
			{
				windowNote.Text = ex.Message;
				windowNote.ForeColor = Color.FromArgb(180, 63, 67);
			}
		}
		finally
		{
			windowMoving = false;
			if (!base.IsDisposed)
			{
				UpdateWindowStatus();
				UpdateDashboard();
				if (closeWhenFinished && !busy)
				{
					Close();
				}
			}
		}
	}

	private string CurrentOptions()
	{
		return SelectedCorrosion().WithOptions(SessionWatch.Options(grades.Select(g => g.Checked).ToArray(), materials.Checked, chests.Checked, corrosion.Checked));
	}

	private void ApplyOptions(string options)
	{
		for (int i = 0; i < grades.Length; i++) grades[i].Checked = options[i] == '1';
		materials.Checked = options[9] == '1';
		chests.Checked = options[10] == '1';
		ApplyCorrosion(CorrosionRules.FromOptions(options));
	}

	private void LoadRunDefaults(string path)
	{
		defaultsPath = path;
		savedOptions = RunDefaults.Load(path);
		if (savedOptions != "")
		{
			// Never guess the user's permitted grades or foreground mode on a damaged file.
			ApplyOptions(savedOptions ?? "000000000000");
			background.Checked = savedOptions == null || savedOptions[savedOptions.Length - 1] == '1';
		}
		RefreshDefaults();
	}

	private string DefaultFlags()
	{
		return CurrentOptions() + (background.Checked ? "1" : "0");
	}

	private void RefreshDefaults()
	{
		if (defaultsStatus == null || grades[grades.Length - 1] == null || corrosionGrades[9] == null) return;
		bool edited = savedOptions != DefaultFlags();
		bool valid = ValidCorrosionSelection();
		saveDefaults.Enabled = saveCorrosion.Enabled = defaultsPath != null && edited && valid && !busy;
		defaultsStatus.Text = !valid ? "请选择腐蚀品质和类型" : savedOptions == null ? "默认规则读取失败，请重新选择" :
			!edited ? "已设为默认" : savedOptions == "" ? "保存运行设置和装备品质" : "改动仅本次生效";
		corrosionSaveStatus.Text = defaultsStatus.Text;
	}

	private void SaveRunDefaults(object sender, EventArgs e)
	{
		if (defaultsPath == null || busy || !ValidCorrosionSelection()) return;
		string flags = DefaultFlags();
		try { RunDefaults.Save(defaultsPath, flags); }
		catch (IOException) { corrosionSaveStatus.Text = defaultsStatus.Text = "写入失败，未保存"; return; }
		catch (UnauthorizedAccessException) { corrosionSaveStatus.Text = defaultsStatus.Text = "无写入权限，未保存"; return; }
		savedOptions = flags;
		RefreshDefaults();
	}

	private void ApplyResumeOptions(string[] args)
	{
		bool recovering = args.Length == 4 && args[0] == SessionWatch.Resume;
		if (recovering || Array.IndexOf(args, "--start-minimized") >= 0)
		{
			background.Checked = true;
			quietStart = minimizeOnShow = true;
			if (IsHandleCreated) UpdateStyles();
			Opacity = 0;
		}
		if (recovering)
		{
			ApplyOptions(args[2]);
			recoveryAttempts = int.Parse(args[3]);
			RefreshControls();
			AppendRecord("已恢复异常退出前的后台挂机选项。");
			return;
		}
		if (Array.IndexOf(args, "--resume-legendary-synthesis") >= 0)
			grades[(int)Grade.Legendary - 1].Checked = true;
		if (Array.IndexOf(args, "--resume-white-synthesis") >= 0)
		{
			corrosionGrades[0].Checked = false;
			if (!corrosionGrades.Any(g => g.Checked)) ApplyCorrosion(CorrosionRules.FromOptions("000000000000"));
			grades[0].Checked = true;
			RefreshControls();
			ShowStatus("已恢复白装合成选项，普通装备参与合成，白装腐蚀已关闭。");
		}
	}
}

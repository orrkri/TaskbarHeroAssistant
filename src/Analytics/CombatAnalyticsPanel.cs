using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class CombatAnalyticsPanel : Panel
{
    private readonly Label dps, interval, status, latest;
    private ManualMeasurements manual;
    private readonly HeroDpsLedger ledger = new HeroDpsLedger();
    private readonly DataGridView individual;
    private readonly ComboBox source;
    private readonly Button enter, open, reload;
    private string lastFile;
    private AnalyticsHeroView[] roster = new AnalyticsHeroView[0];
    private HeroDpsReport report;
    private readonly LiveHeroDamage live = new LiveHeroDamage();
    private readonly Timer liveTimer = new Timer {Interval=2000};
    private readonly bool monitorGame;
    private LiveHeroDamage.Reading liveReading = new LiveHeroDamage.Reading("等待本次游戏的战斗事件。");
    private bool polling;
    private const int LiveSource = 2;
    private const int CardHeight = 342;
    // Same six class keys as the bundled 1.3.2 catalog. Reports also work without a save snapshot.
    private static readonly string[] ClassNames = {"骑士","游侠","法师","牧师","猎人","杀手"};
    internal static IEnumerable<int> ClassKeys()
    { return Enumerable.Range(1,ClassNames.Length).Select(n=>n*100+1); }
    internal static string ClassName(int key)
    {
        int index=key/100-1;
        return key%100==1 && index>=0 && index<ClassNames.Length ? ClassNames[index] : "英雄 "+key;
    }

    private CombatAnalyticsPanel(bool monitorGame)
    {
        this.monitorGame=monitorGame;
        Name = "CombatAnalytics";
        Bounds = new Rectangle(26,68,700,CardHeight);
        BackColor = Color.White;
        LabelAt(this,"英雄实战 DPS",18,8,175,27,12,true);
        open=ButtonAt(this,"导入单场战报或战斗日志","打开战报",213,7,92);
        open.Click += delegate {OpenReport();};
        reload=ButtonAt(this,"重新读取上次选择的战报文件","刷新战报",311,7,87);
        reload.Enabled=false;reload.Click+=delegate {TryLoadFight(lastFile);};
        enter=ButtonAt(this,"录入各英雄在同一场战斗的总伤害","录入伤害",404,7,86);
        enter.Click += delegate {EditFight();};
        source=new ComboBox {Name="HeroDpsSource",AccessibleName="个人 DPS 统计来源",DropDownStyle=ComboBoxStyle.DropDownList,
            Bounds=new Rectangle(18,48,170,28)};
        source.Items.AddRange(new object[]{"导入的单场战报","手动记录 · 本次运行","实时 · 当前战斗"});
        Controls.Add(source);
        LabelAt(this,"每位英雄的普攻与技能总伤害 ÷ 战斗时长",202,46,472,27,9,false);
        individual=CreateGrid(this,"IndividualDps",18,105,664,167);
        AddColumn(individual,"Hero","英雄",23);
        AddColumn(individual,"HeroDps","个人 DPS",21).ToolTipText="只统计能归属到该英雄的普攻与技能伤害。";
        AddColumn(individual,"Window","统计时长",19).ToolTipText="战报按整场时长计算；手动累计只计该英雄有读数的场次。";
        AddColumn(individual,"Source","来源",37);
        LabelAt(this,"队伍清怪 DPS · 估算",18,278,160,26,9,false);
        dps=LabelAt(this,"—",182,278,107,26,10,true);
        dps.Name="EstimatedWaveDps";
        interval=LabelAt(this,"",299,278,380,26,9,false);
        status=LabelAt(this,"",18,306,664,24,9,false);
        latest=LabelAt(this,"正在连接本次战斗。",18,77,664,25,9,false);
        latest.Name="LastManualMeasurement";
        ButtonAt(this,"打开手动测量","手动测量",496,7,86).Click += delegate {
            if (manual == null || manual.IsDisposed) manual = new ManualMeasurements(delegate(string result) {latest.Text=result;});
            if (!manual.Visible) manual.Show(FindForm());
            if (manual.WindowState == FormWindowState.Minimized) manual.WindowState = FormWindowState.Normal;
            manual.Activate();
        };
        ButtonAt(this,"连接本机存档","连接存档",588,7,91).Click += delegate {AnalysisConnection.Prompt(this);};
        source.SelectedIndexChanged+=delegate {
            if(source.SelectedIndex==LiveSource) {
                liveReading=new LiveHeroDamage.Reading("正在连接本次战斗。");
                latest.Text=liveReading.Status;
                if(monitorGame) PollLive();
            } else latest.Text=source.SelectedIndex==1 ? "录入同一场战斗中各英雄的实际伤害。" :
                (lastFile==null ? "选择单场 CSV 或战斗日志。" : Path.GetFileName(lastFile));
            RefreshIndividual();
        };
        source.SelectedIndex=LiveSource;
        liveTimer.Tick+=delegate {PollLive();};
    }

    internal void SetPageVisible(bool show)
    {
        if(!monitorGame) return;
        liveTimer.Enabled=show;
        if(show) PollLive();
        else if(source.SelectedIndex==LiveSource) ShowReading(new LiveHeroDamage.Reading("正在连接本次战斗。"));
    }

    private async void PollLive()
    {
        if(polling || !IsHandleCreated || !Visible || source.SelectedIndex!=LiveSource) return;
        polling=true;
        try {
            LiveHeroDamage.Reading next;
            try {next=await Task.Run(()=>live.Poll());}
            catch(Exception e) {
                if(!(e is IOException || e is UnauthorizedAccessException || e is InvalidDataException ||
                    e is ArgumentException || e is OverflowException || e is FormatException)) throw;
                next=new LiveHeroDamage.Reading("当前日志暂时无法核对，等待下一次更新。");
            }
            if(!IsDisposed && !Disposing && Visible && source.SelectedIndex==LiveSource) ShowReading(next);
        } finally {polling=false;}
    }

    private void ShowReading(LiveHeroDamage.Reading next)
    {
        liveReading=next;
        latest.Text=next.Status;
        RefreshIndividual();
    }

    private void RefreshIndividual()
    {
        bool manualView=source.SelectedIndex==1;
        var known=roster.ToDictionary(h=>h.HeroKey);
        var selected=source.SelectedIndex==LiveSource ? liveReading.Report : report;
        var reportRows=selected==null ? new Dictionary<int,double>() : selected.Rows.ToDictionary(r=>r.HeroKey,r=>r.Damage);
        var keys=roster.Length==0 ? ClassKeys() : roster.Select(h=>h.HeroKey);
        if(!manualView) keys=keys.Concat(reportRows.Keys);
        if(source.SelectedIndex==LiveSource)
            keys=keys.OrderByDescending(k=>reportRows.ContainsKey(k)).ThenByDescending(k=>known.ContainsKey(k) && known[k].Active);
        individual.Rows.Clear();
        foreach(int key in keys.Distinct()) {
            AnalyticsHeroView hero;
            bool named=known.TryGetValue(key,out hero);
            string name=named ? hero.Name : ClassName(key);
            string origin=source.SelectedIndex==LiveSource ? "等待可归属伤害" : "待导入战报", seconds="—", rate="—";
            if(manualView) {
                var sample=ledger.Get(key);
                origin="暂无个人伤害记录";
                if(sample!=null) {
                    origin="手动记录 · "+sample.Samples+" 场";
                    seconds=Duration(sample.Seconds); rate=FormatDps(sample.Dps);
                }
            } else if(selected!=null) {
                double damage;
                origin="本场未记录";
                if(reportRows.TryGetValue(key,out damage)) {
                    rate=FormatDps(damage/selected.Seconds);
                    seconds=Duration(selected.Seconds);origin=selected.Source;
                }
            }
            individual.Rows.Add(name,rate,seconds,origin);
        }
        individual.ClearSelection();
        enter.Enabled=roster.Length==0 || roster.Any(h=>h.Unlocked) || ledger.LastSeconds.HasValue;
    }

    private static string Duration(double seconds) {return seconds.ToString("0.###",CultureInfo.CurrentCulture)+" 秒";}
    private static string FormatDps(double value)
    {
        return value!=0 && value<0.01 ? "< 0.01" : value.ToString("#,##0.##",CultureInfo.CurrentCulture);
    }

    private void OpenReport()
    {
        using(var pick=new OpenFileDialog {Title="打开个人伤害战报",Filter="英雄伤害战报与日志|*.csv;*.tbhlog.gz;run_*.txt|DPS Meter 结算战报|run_*.txt|单场战报 (*.csv)|*.csv|战斗日志 (*.tbhlog.gz)|*.tbhlog.gz",Multiselect=false}) {
            if(pick.ShowDialog(FindForm())!=DialogResult.OK) return;
            TryLoadFight(pick.FileName);
        }
    }

    private async void TryLoadFight(string path)
    {
        open.Enabled=false;reload.Enabled=false;latest.Text="正在读取 "+Path.GetFileName(path)+"…";
        try {
            var next=await Task.Run(()=>HeroDpsReport.Load(path));
            if(!IsDisposed && !Disposing) ShowFight(next,path);
        }
        catch (Exception e) {
            if(!(e is Microsoft.VisualBasic.FileIO.MalformedLineException || e is IOException || e is InvalidDataException ||
                e is FormatException || e is UnauthorizedAccessException || e is ArgumentException || e is OverflowException)) throw;
            if(!IsDisposed && !Disposing) latest.Text="战报未导入 · "+e.Message;
        } finally {
            if(!IsDisposed && !Disposing) {open.Enabled=true;reload.Enabled=lastFile!=null;}
        }
    }

    internal void ShowFight(HeroDpsReport next,string path)
    {
        report=next;lastFile=path;
        source.SelectedIndex=0;
        RefreshIndividual();
        latest.Text=string.Format("最近战报　{0}　·　{1} 名英雄　·　{2}",Path.GetFileName(path),report.Rows.Count,Duration(report.Seconds));
    }

    private void EditFight()
    {
        using(var editor=new HeroFightEditor(roster,ledger)) {
            if(editor.ShowDialog(FindForm())!=DialogResult.OK) return;
            source.SelectedIndex=1;
            RefreshIndividual();
            latest.Text="已更新本次运行的个人伤害记录。";
        }
    }

    internal static DataGridView CreateGrid(Control owner,string name,int x,int y,int width,int height)
    {
        var grid=new DataGridView {Name=name,AccessibleName=name=="IndividualDps"?"各英雄实战 DPS":"本场各英雄伤害",ReadOnly=true,
            Bounds=new Rectangle(x,y,width,height),AutoGenerateColumns=false,RowHeadersVisible=false,
            AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,
            AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight=28,SelectionMode=DataGridViewSelectionMode.CellSelect,MultiSelect=false,
            BackgroundColor=Color.White,BorderStyle=BorderStyle.None,CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,
            EnableHeadersVisualStyles=false,ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,GridColor=Color.FromArgb(226,232,238)};
        grid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(244,247,249);
        grid.RowTemplate.Height=22;
        owner.Controls.Add(grid);return grid;
    }
    internal static DataGridViewColumn AddColumn(DataGridView grid,string name,string text,float weight)
    {
        var column=new DataGridViewTextBoxColumn {Name=name,HeaderText=text,FillWeight=weight,SortMode=DataGridViewColumnSortMode.NotSortable};
        grid.Columns.Add(column);return column;
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing) liveTimer.Dispose();
        if (disposing && manual != null) manual.Dispose();
        base.Dispose(disposing);
    }

    // Reserve the live panel before the form scales. It does not depend on save analysis.
    internal static CombatAnalyticsPanel Install(Panel page,DataGridView heroes,bool monitorGame)
    {
        const int extra = CardHeight + 16;
        foreach (Control child in page.Controls)
            if (child.Top >= 68) child.Top += extra;
        page.AutoScrollMinSize = new Size(page.AutoScrollMinSize.Width,page.AutoScrollMinSize.Height + extra);
        var currentXp = new DataGridViewTextBoxColumn {Name="CurrentExperience",HeaderText="当前经验",
            SortMode=DataGridViewColumnSortMode.NotSortable};
        currentXp.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleRight;
        heroes.Columns.Add(currentXp);
        currentXp.DisplayIndex=2;
        float[] weights={13,9,11,18,18,13,18};
        for(int i=0;i<weights.Length;i++) heroes.Columns[i].FillWeight=weights[i];
        var card=new CombatAnalyticsPanel(monitorGame);
        page.Controls.Add(card);
        return card;
    }

    internal void Bind(AnalyticsView view,Label gold,Label equipmentEmpty,DataGridView heroes,Label stageHint)
    {
        for(int i=0;i<view.Heroes.Count;i++) {
            var hero=view.Heroes[i];
            heroes.Rows[i].Cells["CurrentExperience"].Value=hero.Unlocked ? hero.Experience.ToString("N0",CultureInfo.CurrentCulture) : "—";
        }
        if (!view.Gold.HasValue) gold.Text = "—";
        equipmentEmpty.Text = view.SummaryReport ? "简报未提供穿戴明细。" :
            view.UpdatedUtc.HasValue ? "当前存档中没有已识别的穿戴装备。" : "读取存档后显示装备。";
        stageHint.Text = LevelingHint(view);
        roster=view.Heroes.ToArray();
        RefreshIndividual();
        var wave = view.WaveDps;
        dps.Text = wave.EstimatedDps.HasValue ? wave.EstimatedDps.Value.ToString("N1",CultureInfo.CurrentCulture) : "—";
        interval.Text = wave.Waves > 0 ? string.Format("{0:N0} 波  ·  {1:N1} 秒{2}",wave.Waves,wave.Seconds,
            wave.MeanSecondsPerWave.HasValue ? "  ·  平均 " + wave.MeanSecondsPerWave.Value.ToString("N1") + " 秒/波" : "") : "";
        status.Text = wave.EstimatedDps.HasValue ? wave.State + "  ·  按普通波预计生命计，含清怪间歇。" : wave.State;
    }

    internal static string LevelingHint(AnalyticsView view)
    {
        var active = view.Heroes.Where(h=>h.Active && h.Unlocked).Select(h=>h.HeroKey).Distinct().OrderBy(k=>k).ToArray();
        if (active.Length == 0) return "等待读取上阵队伍。每张地图至少观察 2 个有效区间、满 60 秒后可比较。";
        var candidates = view.Stages.Where(s=>s.StageKey>0 && s.SampleCount>=2 && s.EffectiveSeconds>=60 &&
                s.ExperiencePerHour.HasValue && s.ExperiencePerHour>=0 && !double.IsInfinity(s.ExperiencePerHour.Value) &&
                s.TeamKeys.OrderBy(k=>k).SequenceEqual(active))
            .GroupBy(s=>s.StageKey).Select(g=>g.OrderByDescending(s=>s.EffectiveSeconds).First())
            .OrderByDescending(s=>s.ExperiencePerHour).ThenBy(s=>s.StageKey).ToArray();
        if(candidates.Length<2)
            return string.Format("当前队伍已测 {0}/2 张达标地图。每图需至少 2 个有效区间、累计 60 秒。",candidates.Length);
        var best=candidates[0];
        if(best.ExperiencePerHour==0) return string.Format("当前队伍已有 {0} 张地图达标，观察期间经验收益均为 0。",candidates.Length);
        int ties=candidates.Count(s=>s.ExperiencePerHour==best.ExperiencePerHour);
        return string.Format("已测最快练级图　{0}{1}　·　{2:#,##0.##} 经验/人/小时\n比较范围为当前队伍的 {3} 张达标地图。",
            best.Name,ties>1 ? "（"+ties+" 张并列）" : "",best.ExperiencePerHour.Value,candidates.Length);
    }

    internal static string FormatEta(double? minutes)
    {
        if (!minutes.HasValue || minutes.Value < 0 || double.IsNaN(minutes.Value) || double.IsInfinity(minutes.Value)) return "—";
        if (minutes.Value < 1) return "不到 1 分钟";
        double total = Math.Ceiling(minutes.Value);
        if (total < 60) return total.ToString("0") + " 分钟";
        return string.Format("{0:0}小时 {1:0}分",Math.Floor(total / 60),total % 60);
    }

    internal static Label LabelAt(Control parent,string text,int x,int y,int w,int h,float fontSize,bool bold)
    {
        var label = new Label {Text=text,Bounds=new Rectangle(x,y,w,h),AutoEllipsis=true,BackColor=Color.Transparent,
            ForeColor=Color.FromArgb(41,57,75),TextAlign=ContentAlignment.MiddleLeft,
            Font=new Font("Microsoft YaHei UI",fontSize,bold ? FontStyle.Bold : FontStyle.Regular)};
        parent.Controls.Add(label);
        return label;
    }

    internal static Button ButtonAt(Control parent,string accessibleName,string text,int x,int y,int width)
    {
        var button = new Button {Text=text,AccessibleName=accessibleName,Bounds=new Rectangle(x,y,width,31),
            FlatStyle=FlatStyle.Flat,BackColor=Color.White,ForeColor=Color.FromArgb(15,100,96)};
        button.FlatAppearance.BorderColor=Color.FromArgb(193,215,212);
        parent.Controls.Add(button);
        return button;
    }
}

internal sealed class HeroFightEditor : Form
{
    private readonly AnalyticsHeroView[] roster;
    private readonly HeroDpsLedger ledger;
    private readonly ComboBox mode;
    private readonly TextBox duration;
    private readonly DataGridView entries;
    private readonly Label message;

    internal HeroFightEditor(AnalyticsHeroView[] roster,HeroDpsLedger ledger)
    {
        this.roster=roster;this.ledger=ledger;
        Text="录入各英雄的实战伤害";
        Font=new Font("Microsoft YaHei UI",9f); StartPosition=FormStartPosition.CenterParent; ShowInTaskbar=false;
        AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
        FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;ClientSize=new Size(506,368);
        CombatAnalyticsPanel.LabelAt(this,"共用同一场的战斗时长。逐人填普攻与技能造成的总伤害；没有读数请留空。",16,8,470,40,9,false);
        mode=new ComboBox {AccessibleName="记录方式",Name="FightMode",DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(16,58,155,28)};
        mode.Items.Add("追加一场记录");
        if(ledger.LastSeconds.HasValue) mode.Items.Add("修正上一场");
        Controls.Add(mode);
        CombatAnalyticsPanel.LabelAt(this,"战斗时长（秒）",191,53,114,35,9,false);
        duration=new TextBox {AccessibleName="本场战斗秒数",Name="FightSeconds",Bounds=new Rectangle(312,58,158,28)};
        Controls.Add(duration);
        entries=CombatAnalyticsPanel.CreateGrid(this,"FightEntries",16,102,465,169);
        entries.ReadOnly=false;
        CombatAnalyticsPanel.AddColumn(entries,"Hero","英雄",34).ReadOnly=true;
        CombatAnalyticsPanel.AddColumn(entries,"State","当前状态",24).ReadOnly=true;
        CombatAnalyticsPanel.AddColumn(entries,"Total","本场个人总伤害",42);
        entries.EditMode=DataGridViewEditMode.EditOnEnter;
        message=CombatAnalyticsPanel.LabelAt(this,"0 表示确认本场伤害为零；留空的英雄不计此场。",16,274,475,34,9,false);
        var cancel=CombatAnalyticsPanel.ButtonAt(this,"取消记录","取消",260,321,94);
        cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
        CombatAnalyticsPanel.ButtonAt(this,"保存个人伤害记录","保存本场",367,321,112).Click+=delegate {SaveFight();};
        mode.SelectedIndexChanged+=delegate {LoadMode();};mode.SelectedIndex=0;
    }

    private void LoadMode()
    {
        bool replace=mode.SelectedIndex==1;
        var last=ledger.LastDamage;
        duration.Text=replace && ledger.LastSeconds.HasValue ? ledger.LastSeconds.Value.ToString("R",CultureInfo.CurrentCulture) : "";
        entries.Rows.Clear();
        var keys=roster.Length==0 ? CombatAnalyticsPanel.ClassKeys() : roster.Where(h=>h.Unlocked).Select(h=>h.HeroKey);
        if(replace) keys=keys.Concat(last.Keys);
        foreach(int key in keys.Distinct()) {
            var hero=roster.FirstOrDefault(h=>h.HeroKey==key);
            double damage;
            string old=replace && last.TryGetValue(key,out damage) ? damage.ToString("R",CultureInfo.CurrentCulture) : "";
            int index=entries.Rows.Add(hero==null?CombatAnalyticsPanel.ClassName(key):hero.Name,hero==null?"队伍未知":hero.Active?"上阵":"未上阵",old);
            entries.Rows[index].Tag=key;
        }
    }

    internal bool SaveFight()
    {
        if(!entries.EndEdit()) return false;
        double seconds;
        if(!TryAmount(duration.Text,out seconds) || seconds<=0) {
            message.Text="请填写大于零的战斗秒数。";duration.Focus();return false;
        }
        var damage=new Dictionary<int,double>();
        foreach(DataGridViewRow row in entries.Rows) {
            var cell=row.Cells["Total"];
            string text=Convert.ToString(cell.Value,CultureInfo.CurrentCulture);
            if(string.IsNullOrWhiteSpace(text)) continue;
            double value;
            if(!TryAmount(text,out value) || double.IsInfinity(value/seconds)) {
                message.Text="请核对 "+row.Cells["Hero"].Value+" 的伤害数值。";
                entries.CurrentCell=cell;return false;
            }
            damage[(int)row.Tag]=value;
        }
        if(damage.Count==0) {message.Text="请填写至少一位英雄的总伤害。";return false;}
        try {
            ledger.Record(seconds,damage,mode.SelectedIndex==1);
        } catch(ArgumentException) {message.Text="数据超出可统计范围，请核对战斗时长和伤害数值。";return false;}
        DialogResult=DialogResult.OK;return true;
    }

    private static bool TryAmount(string text,out double value)
    {
        return double.TryParse(text,NumberStyles.Number,CultureInfo.CurrentCulture,out value) && value>=0 && !double.IsInfinity(value);
    }
}

// This window keeps its readings when hidden; disposing the owning analysis page ends the session.
internal sealed class ManualMeasurements : Form
{
    private readonly Action<string> publish;
    private readonly ManualExperienceTracker experience;
    private readonly Stopwatch damageWatch = new Stopwatch();
    private readonly Label damageResult;
    private readonly TextBox reading;
    private readonly ComboBox kind;
    private decimal startValue;

    internal ManualMeasurements(Action<string> publishResult)
    {
        publish=publishResult;
        experience=new ManualExperienceTracker(AppDomain.CurrentDomain.BaseDirectory);
        Text="手动测量"; ShowInTaskbar=false; StartPosition=FormStartPosition.CenterParent;
        AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Microsoft YaHei UI",9f); ClientSize=new Size(508,315);
        FormBorderStyle=FormBorderStyle.FixedDialog; MaximizeBox=false; MinimizeBox=false;
        var tabs=new TabControl {Dock=DockStyle.Fill};
        var xpPage=new TabPage("升级速度") {BackColor=Color.White};
        var damagePage=new TabPage("战斗 DPS") {BackColor=Color.White};
        tabs.TabPages.Add(xpPage); tabs.TabPages.Add(damagePage); Controls.Add(tabs);

        Label(xpPage,"对同一英雄分两次记录等级和本级已获经验。",16,12,468,30);
        Label(xpPage,"英雄",16,62,56,26);
        var hero=Field(xpPage,"英雄名称",76,62,225);
        Label(xpPage,"等级",16,105,56,26);
        var level=new NumericUpDown {AccessibleName="英雄等级",Minimum=1,Maximum=10000,Bounds=new Rectangle(76,105,78,26)};
        xpPage.Controls.Add(level);
        Label(xpPage,"本级经验",174,105,78,26);
        var xp=Field(xpPage,"本级已获经验",252,105,176);
        var xpResult=Label(xpPage,"等待第一次记录。",16,196,465,75);
        Button(xpPage,"记录当前经验",16,150,142).Click+=delegate {
            decimal amount;
            if (hero.Text.Trim().Length == 0 || !Read(xp,out amount)) {
                xpResult.Text="请填写英雄名称和非负经验数值。"; return;
            }
            var result=experience.Record(hero.Text.Trim(),(int)level.Value,(double)amount,DateTime.UtcNow);
            string message=result.State;
            if (result.ExperiencePerHour.HasValue) {
                message=hero.Text.Trim()+"　"+result.ExperiencePerHour.Value.ToString("N0")+" 经验/小时";
                if(result.MinutesToLevel.HasValue) message+="　距升级约 "+CombatAnalyticsPanel.FormatEta(result.MinutesToLevel);
            }
            xpResult.Text=message; publish("手动经验 · "+message);
        };

        Label(damagePage,"先记录起点，战斗一段时间后填写新读数，再点「结束计时」。",16,10,466,32);
        kind=new ComboBox {AccessibleName="伤害读数类型",DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(16,56,180,28)};
        kind.Items.AddRange(new object[]{"单个目标剩余生命","队伍累计伤害"}); kind.SelectedIndex=0; damagePage.Controls.Add(kind);
        Label(damagePage,"当前读数",212,56,74,25);
        reading=Field(damagePage,"当前伤害或生命读数",290,56,160);
        var rule=Label(damagePage,"两次读取同一目标，期间需无回血、无换目标。",16,92,463,32);
        var begin=Button(damagePage,"记录起点",16,145,135);
        var finish=Button(damagePage,"结束计时",164,145,135); finish.Enabled=false;
        damageResult=Label(damagePage,"等待起点读数。",16,192,465,74);
        kind.SelectedIndexChanged+=delegate {
            damageWatch.Reset(); finish.Enabled=false; begin.Text="记录起点"; reading.Clear();
            damageResult.Text="等待起点读数。";
            rule.Text=kind.SelectedIndex==0 ? "两次读取同一目标，期间需无回血、无换目标。" : "两次读取同一队伍的累计伤害，期间计数器需持续累计。";
        };
        begin.Click+=delegate {
            decimal sample;
            if (!Read(reading,out sample)) {damageResult.Text="请填写起点的非负数值。";return;}
            startValue=sample; damageWatch.Restart(); finish.Enabled=true; begin.Text="重新计时";
            damageResult.Text="已记录起点 "+sample.ToString("N0")+"。读取终点时填写新数值，再点「结束计时」。";
            reading.Clear(); reading.Focus();
        };
        finish.Click+=delegate {
            decimal end;
            if(!Read(reading,out end)) {damageResult.Text="请填写终点的非负数值。";return;}
            double seconds=damageWatch.Elapsed.TotalSeconds;
            if(seconds<1) {damageResult.Text="请至少观察 1 秒，再结束计时。";return;}
            double? rate=DamageRate(startValue,end,seconds,kind.SelectedIndex==0);
            if(!rate.HasValue) {
                damageResult.Text="读数方向与所选模式不符，请核对或重新记录起点。";return;
            }
            damageWatch.Stop(); finish.Enabled=false; begin.Text="记录起点";
            decimal change=Math.Abs(end-startValue);
            string scope=kind.SelectedIndex==0?"目标净掉血":"队伍累计伤害";
            damageResult.Text=string.Format("{0} DPS  {1:N1}　（{2:N0} ÷ {3:N1} 秒）",scope,rate.Value,change,seconds);
            publish("手动测量 · "+damageResult.Text);
        };
        FormClosing+=delegate(object sender,FormClosingEventArgs e) {
            if(e.CloseReason==CloseReason.UserClosing) {e.Cancel=true;Hide();}
        };
    }

    internal static double? DamageRate(decimal start,decimal end,double seconds,bool remainingHealth)
    {
        if(start<0 || end<0 || seconds<1 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return null;
        decimal change=remainingHealth ? start-end : end-start;
        return change<0 ? (double?)null : (double)change/seconds;
    }

    private static bool Read(TextBox box,out decimal value)
    {
        return decimal.TryParse(box.Text.Trim(),NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands,
            CultureInfo.CurrentCulture,out value) && value>=0;
    }
    private static TextBox Field(Control page,string name,int x,int y,int w)
    {
        var box=new TextBox {AccessibleName=name,Bounds=new Rectangle(x,y,w,27)};
        page.Controls.Add(box); return box;
    }
    private static Label Label(Control p,string s,int x,int y,int w,int h)
    {return CombatAnalyticsPanel.LabelAt(p,s,x,y,w,h,9,false);}
    private static Button Button(Control p,string text,int x,int y,int w)
    {return CombatAnalyticsPanel.ButtonAt(p,text,text,x,y,w);}
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal sealed partial class GameRobot
{
	private readonly Template corrosionMode = new Template("corrosion_mode");

	private readonly Template corrosionMenu = new Template("corrosion_menu");

	private readonly Template synthesisMenu = new Template("synthesis_menu");

	private readonly Template corrosionUnchecked = new Template("corrosion_unchecked");

	private readonly Template corrosionIdle = new Template("corrosion_idle");

	internal readonly Recognition vision;

	private readonly bool[] allowed;

	private readonly bool storeMaterials;

	internal readonly CancellationToken token;

	private readonly Action<string> report;

	private readonly string dir = AppDomain.CurrentDomain.BaseDirectory;

	internal readonly WorkSession session;

	private readonly bool background;

	private readonly bool collectChests;

	private readonly string backgroundLibrary;

	private VirtualInput virtualInput;

	private int emptyViewTicks;

	private IntPtr game;

	private Point? lastHero;

	private Point? lastCube;

	private string lastMessage = "";

	private int chests
	{
		get
		{
			return session.Chests;
		}
		set
		{
			session.Chests = value;
		}
	}

	private int crafted
	{
		get
		{
			return session.Crafted;
		}
		set
		{
			session.Crafted = value;
			BoundedRecovery.ItemOperationConfirmed();
		}
	}

	private int stored
	{
		get
		{
			return session.Stored;
		}
		set
		{
			session.Stored = value;
			BoundedRecovery.ItemOperationConfirmed();
		}
	}

	private int storedMaterials
	{
		get
		{
			return session.StoredMaterials;
		}
		set
		{
			session.StoredMaterials = value;
			BoundedRecovery.ItemOperationConfirmed();
		}
	}

	private bool InCorrosion(Scene scene)
	{
		if (scene.Cube.HasValue)
		{
			return corrosionMode.Matches(scene.Frame, scene.Cube.Value.X + 72, scene.Cube.Value.Y + 59);
		}
		return false;
	}

	private bool CorrosionBackpackOnly(Scene scene)
	{
		if (InCorrosion(scene))
		{
			return WarehouseChoice.BackpackOnly(scene.Frame, scene.Cube.Value, corrosionUnchecked, corrosion: true);
		}
		return false;
	}

	private List<Rectangle> CorrosionSlots(Scene scene)
	{
		List<Rectangle> list = new List<Rectangle>();
		if (!scene.Cube.HasValue)
		{
			return list;
		}
		for (int i = 0; i < 9; i++)
		{
			Rectangle rectangle = Scene.Material(scene.Cube.Value, i);
			if (!Recognition.EmptyMaterial(scene.Frame, rectangle))
			{
				list.Add(rectangle);
			}
		}
		return list;
	}

	private ulong CorrosionHash(Scene scene)
	{
		ulong num = 1469598103934665603uL;
		foreach (Rectangle item in CorrosionSlots(scene))
		{
			num = (num ^ scene.Frame.Hash(item)) * 1099511628211L;
		}
		return num;
	}

	private bool EnsureCubeMode(bool corrosion)
	{
		if (session.PendingCorrosion != null)
		{
			throw new InvalidOperationException(session.PendingCorrosion.Receipt.PendingMessage("存在上次未核实的腐蚀记录"));
		}
		OpenCube();
		Scene scene = See();
		Point c = scene.Cube.Value;
		if (corrosion ? InCorrosion(scene) : vision.Synthesis.Matches(scene.Frame, c.X + 72, c.Y + 59))
		{
			return true;
		}
		if (CubeBusy())
		{
			throw new RetryableOperationException("魔方仍有待核对请求，暂不切换功能。");
		}
		if (CubeModeMenu.IsProduction(scene)) return false;
		bool nineSlots = InCorrosion(scene) || vision.Synthesis.Matches(scene.Frame, c.X + 72, c.Y + 59);
		if (nineSlots && CorrosionSlots(scene).Count > 0)
		{
			ReturnCubeItems();
		}
		if (!nineSlots && !CubeModeMenu.EmptyInscription(scene))
			throw new RetryableOperationException("未确认魔方当前页面的空槽布局，不退回或使用物品。");
		Click(new Point(c.X + 162, c.Y + 69), false, delegate
		{
			Scene fresh = See();
			return fresh.Cube == c && (nineSlots
				? (InCorrosion(fresh) || vision.Synthesis.Matches(fresh.Frame, c.X + 72, c.Y + 59)) && CorrosionSlots(fresh).Count == 0
				: CubeModeMenu.EmptyInscription(fresh));
		}, true, null, false);
		Wait(150);
		Template label = (corrosion ? corrosionMenu : synthesisMenu);
		int dx = (corrosion ? 47 : 92);
		int dy = (corrosion ? 139 : 86);
		if (!WaitForScene(s => s.Cube == c && label.Matches(s.Frame, c.X + dx, c.Y + dy), 1000))
		{
			if (CubeModeMenu.IsOpen(See()))
				Click(new Point(c.X + 162, c.Y + 69), false, () => See().Cube == c);
			throw new RetryableOperationException("未识别目标魔方菜单，将重新定位。");
		}
		Click(new Point(c.X + 112, c.Y + (corrosion ? 149 : 96)), false, () => label.Matches(See().Frame, c.X + dx, c.Y + dy));
		if (WaitForScene((Scene s) => s.Cube == c && ((!corrosion) ? vision.Synthesis.Matches(s.Frame, c.X + 72, c.Y + 59) : InCorrosion(s)), 1800))
		{
			return true;
		}
		throw new RetryableOperationException("魔方功能切换尚未确认，将重新检查。");
	}

	private bool ResolvePendingCorrosion()
	{
		CorrosionAttempt pendingCorrosion = session.PendingCorrosion;
		if (pendingCorrosion == null)
		{
			return true;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		Scene scene = default(Scene);
		while (stopwatch.ElapsedMilliseconds < 45000)
		{
			scene = See();
			bool flag = InCorrosion(scene) && CorrosionSlots(scene).Count == 0 && corrosionIdle.Matches(scene.Frame, scene.Cube.Value.X + 86, scene.Cube.Value.Y + 383);
			if (ObserveCorrosionReceipt(pendingCorrosion, DateTime.UtcNow, flag, scene, this))
			{
				session.Corroded += pendingCorrosion.Count;
				int index = (int)pendingCorrosion.Quality - 1;
				session.CorrosionCounts[index] += pendingCorrosion.Count;
				session.CorrosionGain[index] += pendingCorrosion.Receipt.PreviewDelta;
				BoundedRecovery.ItemOperationConfirmed();
				session.PendingCorrosion = null;
				session.NeedsSort = true;
				session.Capacity.BeginScan();
				session.InvalidateBag();
				session.LastProgressUtc = DateTime.UtcNow;
				Say(CorrosionReceipt.AppendConfirmed("已确认腐蚀消耗" + Recognition.GradeName(pendingCorrosion.Quality) + "装备 " + pendingCorrosion.Count + " 件；本次累计 " + session.Corroded + " 件。", pendingCorrosion.Receipt));
				return true;
			}
			Wait(500);
		}
		FinishUnverifiedCorrosion(pendingCorrosion, scene, DateTime.UtcNow);
		return false;
	}

	private bool CorrodeItems()
	{
		return CorrosionPass.Run(InspectCorrosionItems, () => session.PendingCorrosion != null || session.PendingCraft != null || session.CubeReturnPending, delegate
		{
			Scene scene = See();
			if (!InCorrosion(scene))
			{
				return false;
			}
			if (!EnsureCubeMode(false)) return false;
			Say("腐蚀检查结束，已切回装备合成，继续处理其他品质。");
			return true;
		}, token);
	}

	private void InspectCorrosionItems()
	{
		if (DateTime.UtcNow < session.CorrosionRetryAfterUtc || (session.PendingCorrosion != null && !ResolvePendingCorrosion()) ||
			!corrosionRules.Enabled || (corrosionRules.Leftovers && corrosionRemainder == null))
		{
			return;
		}
		if (!EnsureCubeMode(true)) return;
		Scene scene = See();
		Point value = scene.Cube.Value;
		if (!CorrosionBackpackOnly(scene))
		{
			Point? target = WarehouseChoice.DisableTarget(scene.Frame, value, corrosionUnchecked, corrosion: true);
			if (target.HasValue)
			{
				Click(target.Value, false, delegate
				{
					Scene fresh = See();
					return fresh.Cube == value && InCorrosion(fresh) &&
						WarehouseChoice.DisableTarget(fresh.Frame, value, corrosionUnchecked, corrosion: true) == target;
				}, beforeMove: false);
			}
			if (!WaitForScene(s => s.Cube == value && CorrosionBackpackOnly(s), 1200))
			{
				throw new RetryableOperationException("腐蚀的仓库选项尚未确认关闭，未投入物品。");
			}
		}
		if (CorrosionSlots(See()).Count > 0)
		{
			ReturnCubeItems();
		}
		if (session.UnverifiedCorrosionBatches != null)
		{
			BeginFreshCorrosionScan(See(), DateTime.UtcNow);
		}
		HomeInventory();
		int batches = 0;
		InventoryScan.WalkUntil(NeedHero, () => ScrollInventory(-1), delegate(Scene page, int pageNumber)
		{
			var loaded = new List<CorrosionItem>();
			foreach (Rectangle bagSlot in page.InventoryItems())
			{
				if (batches >= 12 || session.PendingCorrosion != null || DateTime.UtcNow < session.CorrosionRetryAfterUtc) return true;
				if (corrosionRemainder != null && corrosionRemainder.Count == 0) break;
				Grade visual = Recognition.Quality(page.Frame, bagSlot);
				ulong hash = page.Frame.Hash(bagSlot);
				if (!MayInspectCorrosion(visual, hash)) continue;
				scene = See();
				if (!SameCorrosionBagSlot(page, scene, bagSlot) || scene.Frame.Hash(bagSlot) != hash ||
					!CorrosionBackpackOnly(scene) || scene.Cube != value || CorrosionSlots(scene).Count != loaded.Count)
					throw new RetryableOperationException("腐蚀时背包位置、物品或魔方来源已变化，重新核对。");

				CorrosionItem candidate = ReadCorrosionItem(bagSlot, 1);
				if (candidate == null)
				{
					unreadableForCorrosion.RecordFailure(hash, DateTime.UtcNow);
					continue;
				}
				if (visual >= Grade.Common && visual <= Grade.Rare && visual != candidate.Quality) continue;
				if (corrosionRemainder != null && !CorrosionItem.Take(corrosionRemainder, candidate)) continue;
				// A preview belongs to the complete batch. Never apportion it across grades.
				if (loaded.Count != 0 && loaded[0].Quality != candidate.Quality)
				{
					if (!SubmitCorrosionBatch(page, loaded) || ++batches >= 12) return true;
					loaded.Clear();
				}
				int before = loaded.Count;
				Click(Center(bagSlot), true, delegate
				{
					Scene fresh = See();
					return fresh.Cube == value && SameCorrosionBagSlot(page, fresh, bagSlot) && CorrosionBackpackOnly(fresh) &&
						fresh.Frame.Hash(bagSlot) == hash && CorrosionSlots(fresh).Count == before;
				}, sending: delegate { session.CubeReturnPending = true; });
				if (!WaitForScene(s => s.Cube == value && SameCorrosionBagSlot(page, s, bagSlot) && CorrosionBackpackOnly(s) &&
					CorrosionSlots(s).Count == before + 1 && s.Frame.Hash(bagSlot) != hash, 1500))
				{
					ReturnCubeItems();
					session.CorrosionRetryAfterUtc = DateTime.UtcNow.AddSeconds(30);
					return true;
				}
				loaded.Add(candidate);
				if (loaded.Count == 9)
				{
					if (!SubmitCorrosionBatch(page, loaded)) return true;
					batches++;
					loaded.Clear();
				}
			}
			if (loaded.Count > 0)
			{
				if (!SubmitCorrosionBatch(page, loaded)) return true;
				batches++;
			}
			return batches >= 12 || (corrosionRemainder != null && corrosionRemainder.Count == 0);
		}, token);
		HomeInventory();
	}

	private static bool SameCorrosionBagSlot(Scene page, Scene current, Rectangle slot)
	{
		if (page.Hero.HasValue)
		{
			Point? hero = current.Hero;
			Point? hero2 = page.Hero;
			if (hero.HasValue == hero2.HasValue && (!hero.HasValue || hero.GetValueOrDefault() == hero2.GetValueOrDefault()) && page.InventoryGridKnown && current.InventoryGridKnown && current.InventoryOffset == page.InventoryOffset && page.InventoryItems().Contains(slot))
			{
				return current.InventoryItems().Contains(slot);
			}
		}
		return false;
	}

	private bool SubmitCorrosionBatch(Scene page, List<CorrosionItem> loaded)
	{
		if (session.PendingCorrosion != null)
		{
			throw new InvalidOperationException(session.PendingCorrosion.Receipt.PendingMessage("存在上次未核实的腐蚀记录"));
		}
		Scene scene = See();
		List<Rectangle> list = CorrosionSlots(scene);
		if (list.Count == 0)
		{
			throw new RetryableOperationException("投入的腐蚀物品已经离开魔方，未提交。");
		}
		if (!CorrosionBackpackOnly(scene))
		{
			throw new RetryableOperationException("腐蚀前未确认仅背包模式。");
		}
		Point c = scene.Cube.Value;
		ulong hash = CorrosionHash(scene);
		if (loaded.Count == 0 || loaded.Count != list.Count || loaded.Any(v => v.Quality != loaded[0].Quality))
			throw new RetryableOperationException("腐蚀数量或品质不符，未提交。");
		var expected = new List<CorrosionItem>(loaded);
		foreach (Rectangle item in list)
		{
			Scene check = See();
			if (check.Cube != c || !CorrosionBackpackOnly(check) || CorrosionHash(check) != hash)
				throw new RetryableOperationException("复核期间魔方来源或内容发生变化，未提交腐蚀。");
			if (!CorrosionItem.Take(expected, ReadCorrosionItem(item, 2)))
			{
				ReturnCubeItems();
				session.CorrosionRetryAfterUtc = DateTime.UtcNow.AddSeconds(30);
				Say("腐蚀槽内物品未能与背包名称、品质及类型逐件对应，已退回。");
				return false;
			}
		}
		scene = See();
		if (scene.Cube != c)
		{
			throw new RetryableOperationException("读取腐蚀预览前面板位置变化，重新定位。");
		}
		string preview;
		using (Bitmap crop = scene.Frame.Crop(new Rectangle(c.X + 15, c.Y + 360, 285, 65)))
		{
			preview = Recognition.ReadLarge(crop, token);
		}
		CorrosionReceipt receipt;
		int balance;
		if ((receipt = CorrosionReceipt.Prepare(preview, balance = ReadCorrosionBalance(scene), scene.Cube)) == null)
		{
			Say(CorrosionReceipt.PrecheckFailure(preview, balance, scene.Cube, scene.Frame.Data, scene.Frame.W, scene.Frame.H));
		}
		else
		{
			scene = See();
			Point? cube = scene.Cube;
			Point point = c;
			if (!cube.HasValue || cube.GetValueOrDefault() != point || !CorrosionBackpackOnly(scene) || CorrosionHash(scene) != hash)
			{
				throw new RetryableOperationException("腐蚀材料发生变化，重新核对。");
			}
			if (loaded.Any(item => !SameCorrosionBagSlot(page, scene, item.Slot)))
				throw new RetryableOperationException("腐蚀投入数量或背包位置发生变化，未提交。");
			CorrosionAttempt pending = new CorrosionAttempt(list.Count, hash)
			{
				Quality = loaded[0].Quality,
				Receipt = receipt
			};
			pending.RememberBag(scene, BagHash(scene));
			if (!CorrosionReceipt.PreviouslyUnverified(session.UnverifiedCorrosionBatches, pending.MaterialsHash))
			{
				Proof("最近腐蚀前材料");
				Click(new Point(c.X + 211, c.Y + 291), false, delegate
				{
					Scene scene2 = See();
					Point? cube2 = scene2.Cube;
					Point point2 = c;
					if (!cube2.HasValue || !(cube2.GetValueOrDefault() == point2) || !CorrosionBackpackOnly(scene2))
					{
						return false;
					}
					return CorrosionHash(scene2) == hash && pending.SameBag(scene2, BagHash(scene2)) &&
						pending.Receipt.StartsAt(ReadCorrosionBalance(scene2));
				}, true, delegate
				{
					pending.MarkSubmitted(DateTime.UtcNow);
					session.PendingCorrosion = pending;
					session.CubeReturnPending = false;
				});
				session.Capacity.BeginScan();
				Say("已提交腐蚀：" + list.Count + " 件" + Recognition.GradeName(pending.Quality) + "装备，等待消耗确认。");
				return ResolvePendingCorrosion();
			}
			Say("这一组装备与本次未核实的腐蚀记录相同，已跳过提交并退回背包。");
		}
		ReturnCubeItems();
		session.CorrosionRetryAfterUtc = DateTime.UtcNow.AddMinutes(1.0);
		return false;
	}

	internal string CheckCorrosionView(string action)
	{
		if (session.PendingCorrosion != null)
		{
			throw new InvalidOperationException(session.PendingCorrosion.Receipt.PendingMessage("存在上次未核实的腐蚀记录"));
		}
		game = GameVision.FindWindow();
		virtualInput = ConnectBackground();
		try
		{
			OpenCube();
			Scene scene = See();
			Point c = scene.Cube.Value;
			if (action == "menu")
			{
				Click(new Point(c.X + 162, c.Y + 69), false, () => See().Cube == c);
			}
			if (action == "select-corrosion")
			{
				if (!new Template("corrosion_menu").Matches(scene.Frame, c.X + 47, c.Y + 139))
				{
					throw new InvalidOperationException("未确认腐蚀菜单项");
				}
				Click(new Point(c.X + 112, c.Y + 149), false, () => See().Cube == c);
			}
			if (action == "synthesis")
			{
				EnsureCubeMode(false);
			}
			if (action == "feed")
			{
				CorrodeItems();
			}
			Park();
			Wait(300);
			using (Bitmap bitmap = Capture())
			{
				bitmap.Save(Path.Combine(dir, "corrosion-" + action + ".png"));
			}
			scene = See();
			bool flag = scene.Cube.HasValue && vision.Synthesis.Matches(scene.Frame, scene.Cube.Value.X + 72, scene.Cube.Value.Y + 59);
			if (action == "feed" && session.PendingCorrosion == null && !flag)
			{
				throw new InvalidOperationException("腐蚀检查完成后未切回合成。");
			}
			return "Cube probe saved: " + action + " corrosion=" + InCorrosion(scene) + " synthesis=" + flag + " backpack_only=" + CorrosionBackpackOnly(scene) + " occupied=" + CorrosionSlots(scene).Count + " consumed=" + session.Corroded + " pending=" + (session.PendingCorrosion != null);
		}
		finally
		{
			if (virtualInput != null)
			{
				virtualInput.Dispose();
			}
			virtualInput = null;
		}
	}

	internal GameRobot(bool[] grades, bool materials, CancellationToken cancel, Action<string> output)
		: this(grades, materials, cancel, output, new WorkSession(), false, true)
	{
	}

	internal GameRobot(bool[] grades, bool materials, CancellationToken cancel, Action<string> output, WorkSession state, bool useBackground, bool openChests, string inputLibrary = null, bool corrodeWhite = false)
	{
		session = state;
		background = useBackground;
		collectChests = openChests;
		corrosionRules = state.Corrosion ?? CorrosionRules.FromOptions(corrodeWhite ? "000000000001" : "000000000000");
		backgroundLibrary = inputLibrary;
		vision = new Recognition(cancel);
		allowed = (bool[])grades.Clone();
		for (int i = 0; i < allowed.Length; i++)
			if (corrosionRules.BlocksCraft((Grade)(i + 1), false)) allowed[i] = false;
		storeMaterials = materials;
		token = cancel;
		report = output;
	}

	internal void Say(string text)
	{
		report(text + "\r\n开箱点击 " + chests + "  合成 " + crafted + "  装备入库 " + stored + "  材料入库 " + storedMaterials + "\r\n文字识别 " + session.OcrReads + " 次  复用识别 " + session.CacheHits + " 次");
		if (!(text == lastMessage))
		{
			lastMessage = text;
			TaskbarHeroRunLog.AppendAllText(Path.Combine(dir, "运行记录.txt"), DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8.0)).ToString("MM-dd HH:mm:ss") + "  " + text.Replace("\r", " ").Replace("\n", " ") + Environment.NewLine, Encoding.UTF8);
		}
	}

	internal void Wait(int ms)
	{
		if (token.WaitHandle.WaitOne(ms))
		{
			token.ThrowIfCancellationRequested();
		}
	}

	private void CheckGameWindow()
	{
		token.ThrowIfCancellationRequested();
		if (GameVision.FindWindow() != game)
		{
			throw new InvalidOperationException("游戏进程已变化，已停止。");
		}
	}

	internal Scene See()
	{
		CheckGameWindow();
		using (Bitmap bitmap = Capture())
		{
			Scene scene = vision.Inspect(bitmap);
			if (ConnectionStatus.IsRetrying(scene.Frame, token))
			{
				// Recovery creates a new GameRobot. The alert can disappear before its first frame.
				session.AwaitingReconnect = true;
				throw new RetryableOperationException("游戏服务器无响应，等待游戏重连后继续核对结果。");
			}
			if (scene.Hero.HasValue)
			{
				lastHero = scene.Hero;
			}
			if (scene.Cube.HasValue)
			{
				lastCube = scene.Cube;
			}
			return scene;
		}
	}

	private GameVision.Point ScreenPoint(Point p)
	{
		GameVision.Point point = new GameVision.Point
		{
			X = p.X,
			Y = p.Y
		};
		if (!GameVision.ClientToScreen(game, ref point))
		{
			throw new InvalidOperationException("无法定位游戏窗口。");
		}
		return point;
	}

	private void Move(Point p, int ms)
	{
		token.ThrowIfCancellationRequested();
		if (background)
		{
			if (virtualInput == null)
			{
				throw new InvalidOperationException("后台输入尚未连接。");
			}
			virtualInput.Move(p);
			Wait(ms);
			return;
		}
		GameVision.Point point = ScreenPoint(p);
		InputV2.MovePointer(point.X, point.Y);
		Wait(ms);
		GameVision.Point p2;
		InputV2.GetCursorPos(out p2);
		if (Math.Abs(point.X - p2.X) <= 3 && Math.Abs(point.Y - p2.Y) <= 3)
		{
			return;
		}
		throw new InvalidOperationException("检测到人工移动鼠标，已暂停。");
	}

	internal void Park()
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		Point? point = null;
		do
		{
			vision.InvalidateLayout();
			Scene scene = See();
			if (CubeModeMenu.IsOpen(scene))
			{
				Point value = scene.Cube.Value;
				Click(new Point(value.X + 162, value.Y + 69), false, () => CubeModeMenu.IsOpen(See()), true, null, false);
				point = null;
				continue;
			}
			if (!scene.Hero.HasValue && HeroEntry.FindClosed(scene.Frame, token).HasValue)
			{
				scene = NeedHero();
			}
			Point parkingPoint = scene.ParkingPoint;
			if (!point.HasValue || point.Value != parkingPoint)
			{
				Move(parkingPoint, 80);
				point = parkingPoint;
			}
			if (scene.Hero.HasValue)
			{
				using (Bitmap b = Capture())
				{
					if (Recognition.TooltipBodies(new Pixels(b), token).Count == 0)
					{
						return;
					}
				}
			}
			Wait(50);
		}
		while (stopwatch.ElapsedMilliseconds < 1600);
		Proof("提示关闭失败");
		throw new InvalidOperationException("移开鼠标后仍未确认英雄面板与提示状态，已保存提示关闭失败画面。请检查英雄背包是否展开。");
	}

	internal void Click(Point p, bool right, Func<bool> guard, bool beforeMove = true, Action sending = null, bool parkAfter = true)
	{
		if (beforeMove && guard != null && !guard())
		{
			throw new InvalidOperationException("点击前内容发生变化，已暂停。");
		}
		Move(p, 60);
		GameVision.Point p2;
		InputV2.GetCursorPos(out p2);
		if (!background && InputV2.GetAncestor(InputV2.WindowFromPoint(p2), 2u) != game)
		{
			throw new InvalidOperationException("点击位置被其他窗口遮挡，已暂停。");
		}
		if (!beforeMove && guard != null && !guard())
		{
			throw new InvalidOperationException("点击前复核未通过，已暂停。");
		}
		ClickSequence.Run(delegate(bool down)
		{
			if (down && sending != null)
			{
				sending();
			}
			if (background)
			{
				virtualInput.Button(p, down, right);
			}
			else
			{
				InputV2.Button(down, right);
			}
		}, Wait, delegate
		{
			if (parkAfter)
			{
				Park();
			}
			else
			{
				Move(new Point(4, 4), 80);
			}
		}, token);
	}

	private static Point Center(Rectangle r)
	{
		return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
	}

	private string HoverTextCore(Rectangle r, bool acceptEquipmentWithoutGrade, int corrosionSource)
	{
		Move(Center(r), 60);
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<Rectangle> previous = null;
		ulong? rejectedImage = null;
		int unchanged = 0;
		while (stopwatch.ElapsedMilliseconds < 2000)
		{
			token.ThrowIfCancellationRequested();
			using (Bitmap b = Capture())
			{
				Pixels f = new Pixels(b);
				List<Rectangle> list = corrosionSource == 4 ? Recognition.MaterialTooltipBodies(f, token) : Recognition.TooltipBodies(f, token);
				if (list.Count == 0 || previous == null || !previous.SequenceEqual(list))
				{
					rejectedImage = null;
				}
				else
				{
					// Only suppress repeat storage failures on identical panels.
					// Include their borders, since those establish the panel roles.
					ulong image = 0;
					if (corrosionSource == 3)
						foreach (Rectangle item in list)
							image = image * 31 + f.Hash(Rectangle.Inflate(item, 1, 0));
					if (rejectedImage == image)
					{
						if (++unchanged >= 2) break;
					}
					else
					{
						try
						{
							session.OcrReads++;
							return Recognition.ReadLocatedTooltip(b, list, token, acceptEquipmentWithoutGrade, corrosionSource);
						}
						catch (InvalidOperationException ex)
						{
							if (!ex.Message.StartsWith("未能读清"))
							{
								throw;
							}
							if (corrosionSource == 3) rejectedImage = image;
							unchanged = 0;
						}
					}
				}
				previous = list;
			}
			Wait(rejectedImage.HasValue ? 150 : 60);
		}
		Proof(corrosionSource == 5 ? "饰品合成提示读取失败" : corrosionSource == 4 ? "材料合成提示读取失败" : "提示读取失败");
		throw new InvalidOperationException("未能读清当前物品提示，将稍后重试。");
	}

	private Bitmap Capture()
	{
		token.ThrowIfCancellationRequested();
		if (!background)
		{
			return GameVision.Capture(game);
		}
		return BackgroundControl.Capture(game, token);
	}

	private void Proof(string name)
	{
		using (Bitmap image = Capture())
		{
			FrameCapture.SaveProof(image, Path.Combine(dir, name + ".png"), ImageFormat.Png);
		}
	}

	private Scene NeedHero()
	{
		Scene scene = See();
		if (scene.Hero.HasValue)
		{
			return scene;
		}
		for (int i = 0; i < 2; i++)
		{
			Move(new Point(4, 4), 80);
			vision.InvalidateLayout();
			scene = See();
			if (scene.Hero.HasValue)
			{
				return scene;
			}
			Point? point = HeroEntry.FindClosed(scene.Frame, token);
			if (!point.HasValue)
			{
				Wait(150);
				continue;
			}
			Point target = point.Value;
			Say("英雄背包已收起，正在自动展开。");
			Click(target, false, delegate
			{
				Scene scene2 = See();
				return !scene2.Hero.HasValue && HeroEntry.MatchesClosed(scene2.Frame, target);
			}, true, null, false);
			vision.InvalidateLayout();
			if (WaitForScene((Scene s) => s.Hero.HasValue, 1800))
			{
				Say("背包已自动展开，继续处理。");
				return See();
			}
		}
		Proof("背包展开失败");
		throw new RetryableOperationException("暂未确认背包入口或展开结果，将重新定位后再试。");
	}

	private void ClickToolbar(Scene scene, bool cube)
	{
		Point? target = HeroToolbar.Find(scene, cube);
		if (!target.HasValue)
			throw new RetryableOperationException("未能在英雄底栏确认唯一的" + (cube ? "魔方" : "仓库") + "图标，未点击。");
		Click(target.Value, false, delegate
		{
			Scene fresh = See();
			return fresh.Hero == scene.Hero && HeroToolbar.Find(fresh, cube) == target;
		}, beforeMove: false);
	}

	private void EnsureStash()
	{
		for (int i = 0; i < 2; i++)
		{
			vision.InvalidateLayout();
			Scene scene = NeedHero();
			if (scene.Stash.HasValue)
			{
				return;
			}
			Say((i > 0) ? "仓库未响应，重新定位后再试一次。" : "打开仓库，等待画面确认。");
			ClickToolbar(scene, cube: false);
			vision.InvalidateLayout();
			if (WaitForScene((Scene s) => s.Hero.HasValue && s.Stash.HasValue, 1800))
			{
				return;
			}
		}
		Proof("最近暂停画面");
		throw new InvalidOperationException("仓库连续两次未响应，未转移物品。请检查游戏是否被遮挡。");
	}

	private void CloseCube()
	{
		if (session.PendingCorrosion != null)
		{
			throw new InvalidOperationException(session.PendingCorrosion.Receipt.PendingMessage("存在上次未核实的腐蚀记录"));
		}
		for (int i = 0; i < 2; i++)
		{
			vision.InvalidateLayout();
			Scene scene = NeedHero();
			if (!scene.Cube.HasValue)
			{
				return;
			}
			Say((i > 0) ? "魔方关闭未响应，重新定位后再试一次。" : "关闭魔方，准备检查入库。");
			Point value = scene.Cube.Value;
			Click(new Point(value.X + 288, value.Y + 24), false, delegate
			{
				Point? cube = See().Cube;
				Point? cube2 = scene.Cube;
				return cube == cube2;
			});
			vision.InvalidateLayout();
			if (WaitForScene((Scene s) => s.Hero.HasValue && !s.Cube.HasValue, 1800))
			{
				return;
			}
		}
		Proof("最近暂停画面");
		throw new InvalidOperationException("魔方连续两次未关闭，未尝试入库。已保存最近暂停画面。");
	}

	private void OpenCube()
	{
		if (session.PendingCorrosion != null)
		{
			throw new InvalidOperationException(session.PendingCorrosion.Receipt.PendingMessage("存在上次未核实的腐蚀记录"));
		}
		for (int i = 0; i < 2; i++)
		{
			vision.InvalidateLayout();
			Scene scene = NeedHero();
			if (scene.Cube.HasValue)
			{
				return;
			}
			Say((i > 0) ? "魔方打开未响应，重新定位后再试一次。" : "打开魔方，等待画面确认。");
			ClickToolbar(scene, cube: true);
			vision.InvalidateLayout();
			if (WaitForScene((Scene s) => s.Hero.HasValue && s.Cube.HasValue, 1800))
			{
				return;
			}
		}
		Proof("最近暂停画面");
		throw new InvalidOperationException("魔方连续两次未打开，未执行合成。请检查游戏是否被遮挡。");
	}

	private Scene ScrollInventory(int ticks)
	{
		Scene scene = NeedHero();
		Point point = new Point(scene.Hero.Value.X + 140, scene.Hero.Value.Y + 270);
		Move(point, 80);
		if (background)
		{
			virtualInput.Scroll(point, ticks);
		}
		else
		{
			GameVision.Point p;
			InputV2.GetCursorPos(out p);
			if (InputV2.GetAncestor(InputV2.WindowFromPoint(p), 2u) != game)
			{
				throw new InvalidOperationException("背包滚动位置被其他窗口遮挡，已暂停。");
			}
			InputV2.Scroll(ticks);
		}
		Wait(220);
		Park();
		return NeedHero();
	}

	private Scene HomeInventory()
	{
		try
		{
			InventoryScan.Home(NeedHero, ScrollInventory, vision.CalibrateInventoryGrid, token);
			session.InventoryHomed = true;
			return NeedHero();
		}
		catch (InvalidOperationException)
		{
			Proof("背包定位失败");
			throw;
		}
	}

	private const int FullView = 3 * 7;

	private static int CountVisibleEmpty(Scene scene)
	{
		InventoryScan.RequireGrid(scene);
		return scene.InventoryItems().Count(r => Recognition.Quality(scene.Frame, r) == Grade.Empty);
	}

	// Only the distance is reused. A miss must not skip any part of the
	// normal top-to-bottom measurement.
	private bool TryEmptyView(int ticks)
	{
		if (!background || ticks < 2 || ticks > 10) return false;
		token.ThrowIfCancellationRequested();
		Scene fresh = ScrollInventory(-ticks);
		token.ThrowIfCancellationRequested();
		if (CountVisibleEmpty(fresh) == FullView)
		{
			session.Capacity.ObserveFreeSlots(FullView);
			return true;
		}
		HomeInventory();
		return false;
	}

	private bool ScanInventory(ref int mode)
	{
		int scanMode = mode;
		int hint = emptyViewTicks;
		emptyViewTicks = 0;
		session.Capacity.BeginScan();
		HomeInventory();
		bool direct = scanMode == 2 && TryEmptyView(hint);
		int emptyPage = 0;
		ulong fingerprint = 1469598103934665603uL;
		int num = direct ? 1 : InventoryScan.WalkUntil(NeedHero, () => ScrollInventory(-1), delegate(Scene scene, int page)
		{
			Scene after = scene;
			if (scanMode != 2)
			{
				if (scanMode != 0 && CanScheduleChest() && ChestLocator.Find(scene.Frame, token) != null)
				{
					Say("已发现宝箱，先核对背包空位，随后继续检视装备。");
					scanMode = 2;
				}
				else
				{
					fingerprint = (fingerprint ^ BagHash(scene)) * 1099511628211L;
					Say("检查完整背包：第 " + page + " 段。");
					StoreVisiblePage();
					after = NeedHero();
				}
			}
			int free = CountVisibleEmpty(after);
			session.Capacity.ObserveFreeSlots(free);
			// Only a capacity-only pass may end early. The viewport holds at most
			// three rows of seven and the scan keeps the maximum, never a sum.
			if (free == FullView && emptyPage == 0) emptyPage = page;
			return scanMode == 2 && free == FullView;
		}, token);
		token.ThrowIfCancellationRequested();
		HomeInventory();
		token.ThrowIfCancellationRequested();
		session.Capacity.FinishScan();
		Say((scanMode == 2 ? "已复查背包空位" : "已检查完整背包") + "，共 " + num +
			" 段，已回到顶部，确认空位至少 " + session.Capacity.FreeSlots + " 格。" + (direct ? "（按上次位置重新测量）" : ""));
		mode = scanMode;
		if (scanMode == 2)
		{
			return false;
		}
		if (emptyPage > 0) emptyViewTicks = emptyPage - 1;
		return session.ObserveFullInventory(fingerprint);
	}

	private void StoreVisiblePage()
	{
		Scene s = NeedHero();
		InventoryScan.RequireGrid(s);
		if (CubeModeMenu.IsProduction(s)) return;
		bool flag = false;
		foreach (Rectangle item in s.InventoryItems())
		{
			if (NeedsInspection(s, item))
			{
				flag = true;
			}
		}
		if (!flag)
		{
			return;
		}
		CloseCube();
		EnsureStash();
		s = NeedHero();
		InventoryScan.RequireGrid(s);
		List<Rectangle> list = s.InventoryItems();
		for (int i = 0; i < list.Count; i++)
		{
			if (s.Cube.HasValue || !s.Stash.HasValue)
			{
				throw new InvalidOperationException("入库界面变化，已暂停。");
			}
			Rectangle r = list[i];
			Grade grade = Recognition.Quality(s.Frame, r);
			ulong before = s.Frame.Hash(r);
			if (!NeedsInspection(s, r))
			{
				continue;
			}
			Say(string.Concat("检查背包候选 ", i + 1, "（", grade, "，行偏移 ", s.InventoryOffset, "）"));
			string text;
			try
			{
				text = HoverTextCore(r, grade >= Grade.Common && grade <= Grade.Rare, 3);
			}
			catch (InvalidOperationException ex)
			{
				if (!ex.Message.StartsWith("未能读清") && !ex.Message.StartsWith("OCR 超时"))
				{
					throw;
				}
				if (grade == Grade.Higher)
				{
					Proof("高品质未识别提示");
				}
				Park();
				session.Cache.RecordFailure(before, DateTime.UtcNow);
				Say("入库跳过：未能确认背包目标、品质或材料身份，稍后重试。");
				continue;
			}
			Park();
			session.Cache.Record(before, text, DateTime.UtcNow);
			Say("物品文字：" + Recognition.Compact(text).Substring(0, Math.Min(Recognition.Compact(text).Length, 65)));
			bool flag2 = storeMaterials && Recognition.IsMaterial(text);
			bool eligibleEquipment = Recognition.IsWantedEquipment(text) && !Recognition.IsAllowed(allowed, Recognition.TooltipGrade(text));
			if (!WarehouseRouting.Admit(this, text, flag2, eligibleEquipment))
			{
				continue;
			}
			int warehousePage = WarehouseRouting.Destination(flag2);
			Scene scene = WarehouseRouting.PrepareChecked(this, s, r, before, warehousePage, text, flag2);
			if (scene == null)
			{
				continue;
			}
			s = scene;
			bool flag3 = false;
			Point value = s.Stash.Value;
			for (int j = 0; j < 49; j++)
			{
				if (Recognition.Quality(s.Frame, new Rectangle(value.X + 19 + j % 7 * 40, value.Y + 98 + j / 7 * 40, 36, 36)) == Grade.Empty)
				{
					flag3 = true;
				}
			}
			if (!flag3)
			{
				WarehouseRouting.Deferred(this, warehousePage);
				continue;
			}
			Say((flag2 ? "材料" : "装备") + WarehouseRouting.TransferLabel(warehousePage) + Recognition.Compact(text).Substring(0, Math.Min(Recognition.Compact(text).Length, 45)));
			Click(Center(r), true, delegate
			{
				Scene scene3 = See();
				if (!WarehouseRouting.IsPage(scene3, warehousePage))
				{
					return false;
				}
				if (!scene3.InventoryGridKnown || !scene3.InventoryItems().Contains(r))
				{
					return false;
				}
				Point? hero = scene3.Hero;
				Point? hero2 = s.Hero;
				if (hero.HasValue == hero2.HasValue && (!hero.HasValue || hero.GetValueOrDefault() == hero2.GetValueOrDefault()) && scene3.InventoryOffset == s.InventoryOffset)
				{
					Point? stash = scene3.Stash;
					Point? stash2 = s.Stash;
					if (stash.HasValue == stash2.HasValue && (!stash.HasValue || stash.GetValueOrDefault() == stash2.GetValueOrDefault()) && !scene3.Cube.HasValue)
					{
						return scene3.Frame.Hash(r) == before;
					}
				}
				return false;
			});
			Wait(500);
			Scene scene2 = See();
			if (WarehouseRouting.IsPage(scene2, warehousePage))
			{
				Rectangle rectangle = Rectangle.Intersect(r, new Rectangle(s.Hero.Value.X + 20, s.Hero.Value.Y + 213, 282, 115));
				int num = 0;
				int num2 = 0;
				for (int num3 = rectangle.Top + 2; num3 < rectangle.Bottom - 2; num3++)
				{
					for (int num4 = rectangle.Left + 2; num4 < rectangle.Right - 2; num4++)
					{
						num2++;
						if (scene2.Frame.R(num4, num3) < 35 && scene2.Frame.G(num4, num3) < 35 && scene2.Frame.B(num4, num3) < 35)
						{
							num++;
						}
					}
				}
				if (scene2.Frame.Hash(r) != before && num2 >= 100 && !((double)num < (double)num2 * 0.85))
				{
					if (flag2)
					{
						storedMaterials++;
					}
					else
					{
						stored++;
					}
					Proof(flag2 ? "最近材料入库结果" : "最近入库结果");
					Say(WarehouseRouting.Receipt(text, warehousePage, flag2) + stored + " 件，材料 " + storedMaterials + " 组。");
					s = scene2;
					continue;
				}
			}
			throw new RetryableOperationException("入库后画面尚未确认，将重新识别物品与仓库后继续。");
		}
	}

	private bool NeedsInspection(Scene s, Rectangle slot)
	{
		if (!IsStoreCandidate(Recognition.Quality(s.Frame, slot)))
		{
			return false;
		}
		ulong hash = s.Frame.Hash(slot);
		DateTime utcNow = DateTime.UtcNow;
		string text;
		if (session.Cache.TryGet(hash, utcNow, out text))
		{
			bool flag = (storeMaterials && Recognition.IsMaterial(text)) || (WarehouseRouting.CachedEquipmentAllowed(text) && !Recognition.IsAllowed(allowed, Recognition.TooltipGrade(text)));
			if (!flag)
			{
				session.CacheHits++;
			}
			return flag;
		}
		return session.Cache.ShouldRead(hash, utcNow);
	}

	private bool WaitForScene(Func<Scene, bool> ready, int timeout)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		do
		{
			vision.InvalidateLayout();
			if (ready(See()))
			{
				return true;
			}
			Wait(60);
		}
		while (stopwatch.ElapsedMilliseconds < timeout);
		return false;
	}

	private bool IsStoreCandidate(Grade g)
	{
		if (g != Grade.Empty)
		{
			if (!storeMaterials && g != Grade.Higher)
			{
				return g == Grade.Unknown;
			}
			return true;
		}
		return false;
	}

	internal void SaveCubeRejection(Scene scene)
	{
		if (dir == null) return;
		using (Bitmap image = scene.Frame.Crop(new Rectangle(0, 0, scene.Frame.W, scene.Frame.H)))
			FrameCapture.SaveProof(image, Path.Combine(dir, "魔方选项复核失败.png"), ImageFormat.Png);
	}

	private bool CheckAutofill(Point cube)
	{
		for (int attempt = 0; ; attempt++)
		{
			Scene fresh = See();
			string rejected;
			if (fresh.Cube != cube)
				rejected = "魔方位置已变化";
			else if (!vision.Synthesis.Matches(fresh.Frame, cube.X + 72, cube.Y + 59))
				rejected = "未确认合成模式";
			else if (!WarehouseChoice.BackpackOnly(fresh.Frame, cube, vision.Unchecked))
				rejected = "未确认仅背包来源";
			else if (!Recognition.SingleBatch(fresh.Frame, cube))
				rejected = "未确认单次合成模式，请检查魔方右下角开关";
			else if (!vision.AutofillEquipment(fresh.Frame, cube))
			{
				// Re-read a transient highlight without sending any input.
				if (background && attempt < 2)
				{
					Wait(90);
					continue;
				}
				rejected = "未确认装备图标";
			}
			else return true;

			// Preserve the exact rejected frame before moving off the button.
			using (Bitmap image = fresh.Frame.Crop(new Rectangle(0, 0, fresh.Frame.W, fresh.Frame.H)))
				FrameCapture.SaveProof(image, Path.Combine(dir, "自动填充复核失败.png"), ImageFormat.Png);
			throw new RetryableOperationException("自动填充前" + rejected + "，未点击。");
		}
	}

	private void Synthesize()
	{
		OpenCube();
		if (!EnsureCubeMode(false)) return;
		CubePreparation.Configure(this);
		Wait(100);
		Scene s = See();
		Point c = s.Cube.Value;
		if (!vision.Synthesis.Matches(s.Frame, c.X + 72, c.Y + 59) || !vision.IsEquipment(s.Frame, c))
		{
			Proof("配置检查失败");
			throw new InvalidOperationException("请把魔方切换到合成，并将自动填充类别设为装备。模式=" + vision.Synthesis.Matches(s.Frame, c.X + 72, c.Y + 59) + "，类别=" + vision.IsEquipment(s.Frame, c));
		}
		if (!WarehouseChoice.BackpackOnly(s.Frame, c, vision.Unchecked))
			throw new RetryableOperationException("魔方材料来源发生变化，未填充。");
		if (!Recognition.SingleBatch(s.Frame, c))
		{
			Say("未确认单次合成模式，请检查魔方右下角开关，暂缓装备合成。");
			return;
		}
		int num = 0;
		int num2 = -1;
		for (int num3 = 0; num3 < 9; num3++)
		{
			if (Recognition.Quality(s.Frame, Scene.Material(c, num3)) == Grade.Empty)
			{
				num++;
			}
			else
			{
				num2 = num3;
			}
		}
		if (num == 8 && num2 >= 0)
		{
			Rectangle r = Scene.Material(c, num2);
			session.Capacity.BeginScan();
			Click(Center(r), true, delegate
			{
				Point? cube = See().Cube;
				Point? cube2 = s.Cube;
				Point? point = cube;
				Point? point2 = cube2;
				return point == point2;
			});
			Wait(350);
			s = See();
		}
		bool startedEmpty = EmptyGrid(s, c);
		Click(new Point(c.X + 95, c.Y + 290), false, () => CheckAutofill(c), beforeMove: false);
		Wait(350);
		s = See();
		Grade grade;
		ulong hash;
		string text = vision.CubeGuard(s, allowed, out grade, out hash);
		if (text != null)
		{
			Proof("当前合成识别");
			Say("本批未合成。原因：" + ExplainSkippedBatch(s, c, "装备", text));
			var remainder = startedEmpty && text == "材料不足 9 件" ? ReadRemainder(s, c, false) : null;
			ReturnCubeItems();
			CorrodeReturned(remainder);
			return;
		}
		Say("9 个材料槽已通过背景检查，核对" + Recognition.GradeName(grade) + "配方。");
		if (!vision.RecipeAgrees(s, grade))
		{
			throw new InvalidOperationException("游戏配方品质未能与材料品质对应，未合成。");
		}
		if (Recognition.IsConcreteHighGrade(grade))
		{
			List<string> list = new List<string>();
			for (int num4 = 0; num4 < 9; num4++)
			{
				string item = HoverText(Scene.Material(c, num4), false);
				Park();
				list.Add(item);
			}
			if (!Recognition.HighItemsAgree(list, grade))
			{
				throw new InvalidOperationException("高品质材料逐件文字核对失败，未合成。");
			}
		}
		Wait(400);
		Scene scene = See();
		Grade grade2;
		ulong hash2;
		if (vision.CubeGuard(scene, allowed, out grade2, out hash2) != null || grade2 != grade || hash2 != hash || !vision.RecipeAgrees(scene, grade))
		{
			throw new InvalidOperationException("材料在检查过程中发生变化，未合成。");
		}
		Proof("最近合成前材料");
		ulong[] array = new ulong[9];
		for (int num5 = 0; num5 < 9; num5++)
		{
			array[num5] = scene.Frame.Hash(Scene.Material(scene.Cube.Value, num5));
		}
		session.PendingCraft = new CraftAttempt(grade, hash, array);
		SubmitPendingCraft();
		ResolvePendingCraft();
	}

	private bool OriginalCraftStillReady(Scene scene, CraftAttempt pending)
	{
		Grade grade;
		ulong hash;
		if (vision.CubeGuard(scene, allowed, out grade, out hash) == null && grade == pending.Grade && hash == pending.MaterialsHash)
		{
			return vision.RecipeAgrees(scene, grade);
		}
		return false;
	}

	private void SubmitPendingCraft()
	{
		CraftAttempt pending = session.PendingCraft;
		Scene scene = See();
		if (pending == null || !OriginalCraftStillReady(scene, pending))
		{
			throw new RetryableOperationException("合成前材料发生变化，将重新核对未完成请求。");
		}
		Point value = scene.Cube.Value;
		Click(new Point(value.X + 229, value.Y + 290), false, () => OriginalCraftStillReady(See(), pending), true, delegate
		{
			pending.MarkSubmitted(DateTime.UtcNow);
		});
		Say("合成请求已发送，等待游戏确认；本批提交 " + pending.Submissions + " 次。");
	}

	private void ResolvePendingCraft()
	{
		if (session.PendingCraft != null && session.PendingCraft.Kind != CraftAttempt.Category.Equipment)
		{
			ResolveSpecialResult(session.PendingCraft);
			return;
		}
		ulong num = 0uL;
		int num2 = 0;
		if (session.PendingCraft != null)
		{
			session.PendingCraft.ResetIdleObservation();
		}
		while (session.PendingCraft != null)
		{
			token.ThrowIfCancellationRequested();
			CraftAttempt pendingCraft = session.PendingCraft;
			Scene scene = See();
			ulong fingerprint;
			bool flag = CraftIdle.TryRead(vision, scene, token, out fingerprint);
			if (pendingCraft.ObserveIdle(DateTime.UtcNow, flag, fingerprint))
			{
				Proof("合成空闲恢复");
				if (session.ReconcileEmptyCraft(pendingCraft))
				{
					Say((pendingCraft.Submissions > 0) ? "魔方已稳定恢复空闲，结束旧的合成等待；上次结果未计入成功次数，重新检查背包并继续。" : "魔方已稳定恢复空闲，取消未发送的合成准备，重新检查背包并继续。");
					break;
				}
			}
			if (!scene.Cube.HasValue)
			{
				OpenCube();
				continue;
			}
			Point value = scene.Cube.Value;
			if (!vision.Synthesis.Matches(scene.Frame, value.X + 72, value.Y + 59) || !vision.IsEquipment(scene.Frame, value))
			{
				Say("上一批合成结果未确认。请核对魔方上方是否为“合成”、下方自动填充是否为装备（剑图标）；识别后会自动继续。");
				Wait(2000);
				continue;
			}
			int num3 = 0;
			Rectangle result = Rectangle.Empty;
			for (int i = 0; i < 9; i++)
			{
				Rectangle rectangle = Scene.Material(scene.Cube.Value, i);
				if (Recognition.EmptyMaterial(scene.Frame, rectangle))
				{
					num3++;
				}
				else
				{
					result = rectangle;
				}
			}
			if (num3 >= 8)
			{
				if (num3 == 9 && !pendingCraft.ResultCounted)
				{
					Say(flag ? "魔方已空，正在确认空闲状态以恢复后续任务。" : "材料槽已清空，等待产物或明确的空闲状态。");
					Wait(1000);
					continue;
				}
				if (!pendingCraft.ResultCounted)
				{
					ulong num4 = scene.Frame.Hash(result);
					Grade grade = Recognition.Quality(scene.Frame, result);
					if (grade == Grade.Higher || (grade == Grade.Unknown && pendingCraft.Grade >= Grade.Legendary))
					{
						try
						{
							grade = Recognition.TooltipGrade(HoverText(result, false));
						}
						catch (InvalidOperationException)
						{
							grade = Grade.Unknown;
						}
						Park();
						if (See().Frame.Hash(result) != num4)
						{
							num2 = 0;
							continue;
						}
					}
					num2 = (pendingCraft.MatchesResult(grade, num4, result == Scene.Material(value, 4)) ? ((num4 != num) ? 1 : (num2 + 1)) : 0);
					num = num4;
					if (num2 < 2)
					{
						Say("正在复核魔方中的单件物品是否为本批产物。");
						Wait(500);
						continue;
					}
				}
				if (pendingCraft.MarkResultCounted())
				{
					crafted++;
					session.LastProgressUtc = DateTime.UtcNow;
					Proof("最近合成结果");
					Say("已确认完成 " + crafted + " 次合成，正在取回产物。");
				}
				if (num3 == 9)
				{
					session.PendingCraft = null;
					session.NeedsSort = true;
					break;
				}
				if (DateTime.UtcNow - pendingCraft.LastPickupUtc >= TimeSpan.FromSeconds(3.0))
				{
					ulong resultHash = scene.Frame.Hash(result);
					Point cube = scene.Cube.Value;
					pendingCraft.LastPickupUtc = DateTime.UtcNow;
					session.Capacity.BeginScan();
					Click(Center(result), true, delegate
					{
						Scene scene2 = See();
						return scene2.Cube == cube && scene2.Frame.Hash(result) == resultHash;
					});
				}
				Wait(500);
			}
			else
			{
				num2 = 0;
				bool identicalRecipe = OriginalCraftStillReady(scene, pendingCraft);
				if (pendingCraft.CanResubmit(DateTime.UtcNow, identicalRecipe, false))
				{
					Say("上次在发送前被中断，原材料复核通过，提交本批合成。");
					SubmitPendingCraft();
				}
				Say((pendingCraft.Submissions == 0) ? "合成尚未发送，等待原材料状态恢复。" : "合成请求已发送，等待游戏返回明确结果。");
				Wait(1000);
			}
		}
	}

	private CraftAttempt.Category? ReturnPage(Scene scene, Point cube)
	{
		// A full backpack may lack a grid marker. The only click is inside the cube.
		if (scene.Cube != cube || !scene.Hero.HasValue ||
			session.PendingCraft != null || session.PendingCorrosion != null) return null;
		if (!session.SpecialModePending && CubePreparation.EquipmentReady(this, scene, cube))
			return CraftAttempt.Category.Equipment;
		// After a restart a previously loaded accessory or material page may still be open.
		if (!session.MaterialModePending && CubePreparation.AccessoryReady(this, scene, cube))
			return CraftAttempt.Category.Accessory;
		if (!session.AccessoryModePending && CubePreparation.MaterialReady(this, scene, cube))
			return CraftAttempt.Category.Material;
		return null;
	}

	// The arrow pulses under the pointer. Sample its 2x2 pixels by shape,
	// including the black outline, instead of matching an animation frame.
	private const string ReturnArrow =
		".#X#...." +
		"#XX###.." +
		"XXXXXX#." +
		"#XX###X#" +
		".#X#.#X#" +
		"..###X#." +
		"....##..";

	private static bool HasReturnArrow(Scene scene, Point cube)
	{
		Pixels frame = scene.Frame;
		var icon = new Rectangle(cube.X + 76, cube.Y + 234, 16, 14);
		if (!frame.Contains(icon)) return false;
		for (int i = 0; i < ReturnArrow.Length; i++)
		{
			int x = icon.X + 1 + (i % 8) * 2, y = icon.Y + 1 + (i / 8) * 2;
			int r = frame.R(x, y), g = frame.G(x, y), b = frame.B(x, y);
			char pixel = r + g + b < 30 ? '#' : r >= 110 && g >= 90 && r > b ? 'X' : '.';
			if (pixel != ReturnArrow[i]) return false;
		}
		return true;
	}

	private static bool HasReturnTip(Pixels frame, Point cube)
	{
		var tip = new Rectangle(cube.X + 18, cube.Y + 201, 130, 22);
		if (!frame.Contains(tip)) return false;
		int letters = 0;
		for (int x = tip.Left; x < tip.Right; x++)
		{
			if (frame.R(x, tip.Top + 2) > 15 || frame.R(x, tip.Bottom - 3) > 15) return false;
			for (int y = tip.Top + 6; y < tip.Bottom - 6; y++)
				if (frame.R(x, y) > 128) letters++;
		}
		return letters >= 320 && letters <= 380;
	}

	private static bool SameReturnGrid(Scene initial, Scene fresh, Point cube)
	{
		// Hovering the arrow shows “一键取出方块中的物品” over the lower left
		// of the grid. Compare all visible cells, including both sides of this strip.
		var grid = new Rectangle(cube.X + 98, cube.Y + 136, 116, 116);
		if (initial.Frame.Hash(grid) == fresh.Frame.Hash(grid)) return true;
		if (!HasReturnTip(fresh.Frame, cube)) return false;
		var top = new Rectangle(grid.X, grid.Y, 116, 65);
		var side = new Rectangle(grid.X + 50, grid.Y + 65, 66, 22);
		var bottom = new Rectangle(grid.X, grid.Y + 87, 116, 29);
		return initial.Frame.Hash(top) == fresh.Frame.Hash(top) && initial.Frame.Hash(side) == fresh.Frame.Hash(side)
			&& initial.Frame.Hash(bottom) == fresh.Frame.Hash(bottom);
	}

	private bool ReturnAll(Scene initial)
	{
		if (!initial.Cube.HasValue) return false;
		Point cube = initial.Cube.Value;
		if (!HasReturnArrow(initial, cube) || InCorrosion(initial)) return false;
		var category = ReturnPage(initial, cube);
		if (!category.HasValue || EmptyGrid(initial, cube))
			throw new RetryableOperationException("撤回前未确认合成类别、来源或物品，暂不点击。");
		session.Capacity.BeginScan();
		Click(new Point(cube.X + 83, cube.Y + 241), false, delegate
		{
			Scene fresh = See();
			if (fresh.Hero == initial.Hero && ReturnPage(fresh, cube) == category &&
				HasReturnArrow(fresh, cube) && SameReturnGrid(initial, fresh, cube)) return true;
			SaveCubeRejection(fresh);
			throw new RetryableOperationException("撤回按钮或九格内容发生变化，未点击。");
		}, beforeMove: false);
		int emptyFrames = 0;
		if (!WaitForScene(delegate(Scene check)
		{
			bool cleared = check.Hero == initial.Hero && ReturnPage(check, cube) == category &&
				EmptyGrid(check, cube) && !HasReturnArrow(check, cube);
			emptyFrames = cleared ? emptyFrames + 1 : 0;
			return emptyFrames >= 2;
		}, 1800))
			throw new RetryableOperationException("一键撤回后尚未确认九格清空，暂不重复点击。");
		Say("已一键撤回未合成物品，确认魔方九格已清空。");
		return true;
	}

	internal void ReturnCubeItems()
	{
		if (session.PendingCraft != null)
			throw new InvalidOperationException("上一批合成结果尚未核对，不能撤回。");
		if (session.PendingCorrosion != null)
		{
			throw new InvalidOperationException(session.PendingCorrosion.Receipt.PendingMessage("存在上次未核实的腐蚀记录"));
		}
		session.CubeReturnPending = true;
		Scene first = See();
		if (ReturnAll(first))
		{
			session.CubeReturnPending = false;
			return;
		}
		for (int num = 8; num >= 0; num--)
		{
			Scene s = num == 8 ? first : See();
			if (!s.Cube.HasValue)
			{
				throw new RetryableOperationException("退回材料时魔方面板已关闭，将重新打开后继续。");
			}
			if (CubeModeMenu.IsProduction(s))
				throw new RetryableOperationException("物品尚未退回，请先将魔方从制作切回原页面。");
			Rectangle slot = Scene.Material(s.Cube.Value, num);
			if (session.SpecialModePending && !SpecialReady(s, s.Cube.Value, session.AccessoryModePending))
				throw new RetryableOperationException("退回物品前来源或类别已变化，暂不点击。");
			if (!Recognition.EmptyMaterial(s.Frame, slot))
			{
				ulong before = s.Frame.Hash(slot);
				session.Capacity.BeginScan();
				Click(Center(slot), true, delegate
				{
					Scene scene = See();
					return scene.Cube == s.Cube && !CubeModeMenu.IsProduction(scene) && scene.Frame.Hash(slot) == before &&
						(!session.SpecialModePending || SpecialReady(scene, s.Cube.Value, session.AccessoryModePending));
				});
				if (!WaitForScene((Scene check) => check.Cube == s.Cube && Recognition.EmptyMaterial(check.Frame, slot), 1200))
				{
					throw new RetryableOperationException("材料仍在魔方中，将等待背包空位并继续核对退回结果。");
				}
			}
		}
		session.CubeReturnPending = false;
	}

	private void OpenChests()
	{
		int num = ChestDrain.Run(delegate
		{
			if (!session.Capacity.CanOpenChest)
			{
				return false;
			}
			ChestTarget target = ChestLocator.Find(See().Frame, token);
			if (target == null)
			{
				Wait(200);
				target = ChestLocator.Find(See().Frame, token);
			}
			if (target == null)
			{
				return false;
			}
			Click(Center(target.Bounds), false, () => target.Matches(See().Frame));
			chests++;
			session.Capacity.RecordChestClick();
			session.Cache.lootGeneration++;
			session.LastProgressUtc = DateTime.UtcNow;
			Say("连续开箱：" + target.Kind + "，累计点击 " + chests + " 次。");
			Wait(300);
			return true;
		}, token);
		if (num > 0)
		{
			session.NeedsSort = true;
			Say("本轮已连续点击 " + num + " 个箱子，开始整理背包。");
		}
	}

	private void SortBag()
	{
		Scene s = NeedHero();
		Point value = s.Hero.Value;
		Click(new Point(value.X + 94, value.Y + 354), false, delegate
		{
			Point? hero = See().Hero;
			Point? hero2 = s.Hero;
			Point? point = hero;
			Point? point2 = hero2;
			return point == point2;
		});
		Wait(300);
	}

	internal void Run(bool once)
	{
		if (session.PendingCorrosion != null)
		{
			throw new InvalidOperationException(session.PendingCorrosion.Receipt.PendingMessage("存在上次未核实的腐蚀记录"));
		}
		WarehouseRouting.Reset();
		game = GameVision.FindWindow();
		session.Prepare(game);
		session.Capacity.BeginScan();
		vision.InvalidateLayout();
		if (!background)
		{
			InputV2.Focus(game);
		}
		InputV2.SetThreadExecutionState(2147483649u);
		try
		{
			WaitForConnection();
			if (background)
			{
				virtualInput = ConnectBackground();
			}
			if (session.PendingCorrosion != null)
			{
				ResolvePendingCorrosion();
			}
			if (session.SpecialModePending)
			{
				if (session.PendingCraft != null) ResolvePendingCraft();
				RestoreEquipmentMode();
			}
			if (session.CubeReturnPending && session.PendingCorrosion == null)
			{
				OpenCube();
				ReturnCubeItems();
				session.PendingCraft = null;
			}
			if (session.PendingCraft != null)
			{
				ResolvePendingCraft();
			}
			List<string> list = new List<string>();
			for (int i = 0; i < allowed.Length; i++)
			{
				if (allowed[i])
				{
					list.Add(Recognition.GradeName((Grade)(i + 1)));
				}
			}
			Say("开始：允许合成 " + string.Join("、", list.ToArray()) + "；材料入库" + (storeMaterials ? "开启" : "关闭") + "；装备按已保存的入库品质筛选，合成优先。");
			Park();
			HomeInventory();
			Proof("背包定位");
			do
			{
				Scene scene = NeedHero();
				if (KeepProductionPage(scene))
				{
					if (once) break;
					Wait(750);
					continue;
				}
				int num = chests;
				bool flag = session.Capacity.ShouldProcessFirst(WarehouseRouting.AllDeferred(storeMaterials));
				if (CanScheduleChest() && !flag)
				{
					OpenChests();
					scene = NeedHero();
				}
				ulong fingerprint = BagHash(scene);
				if (session.ShouldProcess(fingerprint, DateTime.UtcNow) || session.NeedsSort || (flag && DateTime.UtcNow >= session.SpaceRetryAfterUtc))
				{
					if (flag)
					{
						Say("优先整理并合成背包装备，确认空位后再开箱。");
					}
					bool flag2 = session.BagChanged(fingerprint) || chests != num;
					if (flag2 || session.NeedsSort)
					{
						Say("背包有变化，整理并检查新增物品。");
						SortBag();
						session.NeedsSort = false;
					}
					int num2 = stored + storedMaterials;
					int num3 = crafted;
					bool flag3 = false;
					if ((corrosionRules.Enabled && !corrosionRules.Leftovers) || session.PendingCorrosion != null)
					{
						flag3 = CorrodeItems();
					}
					if (session.AccessoryEnabled && DateTime.UtcNow >= session.NextAccessoryCheckUtc)
						flag2 |= SynthesizeAccessories();
					if (session.MaterialGrades.Any(enabled => enabled) && DateTime.UtcNow >= session.NextMaterialCheckUtc)
						flag2 |= SynthesizeMaterials();
					flag2 |= StoreWanted(prioritizeSpace: true);
					if (session.PendingCorrosion == null && allowed.Any((bool x) => x) && (flag2 || flag3 || stored + storedMaterials != num2 || flag))
					{
						for (int num4 = 0; num4 < 12; num4++)
						{
							int num5 = crafted;
							Synthesize();
							if (crafted == num5)
							{
								if (!session.Capacity.Known)
								{
									RefreshSpaceAfterReturn();
								}
								break;
							}
							StoreWanted();
						}
					}
					session.MarkProcessed(BagHash(NeedHero()), DateTime.UtcNow);
					session.LastProgressUtc = DateTime.UtcNow;
					if (stored + storedMaterials != num2 || crafted != num3)
					{
						session.NeedsSort = true;
					}
					session.SpaceRetryAfterUtc = DateTime.UtcNow.AddSeconds(15.0);
					if (flag && collectChests)
					{
						if (session.Capacity.CanOpenChest)
						{
							OpenChests();
						}
						else
						{
							Say("背包空位不足，保留箱子；继续检查可合成或可入库物品。");
						}
					}
					Say("本批检查完成；等待新物品，未读清的格子稍后重试。");
				}
				if (once)
				{
					Say("本轮结束：开箱点击 " + chests + "，确认合成 " + crafted + "，装备入库 " + stored + "，材料入库 " + storedMaterials);
					break;
				}
				Wait(750);
			}
			while (!token.IsCancellationRequested);
		}
		finally
		{
			try
			{
				if (virtualInput != null)
				{
					virtualInput.Dispose();
				}
			}
			finally
			{
				virtualInput = null;
				session.InventoryHomed = false;
				session.InvalidateBag();
				InputV2.SetThreadExecutionState(2147483648u);
			}
		}
	}

	private void WaitForConnection()
	{
		int readyFrames = 0;
		while (true)
		{
			CheckGameWindow();
			ConnectionStatus.Warning warning;
			using (Bitmap b = Capture())
			{
				Pixels frame = new Pixels(b);
				warning = ConnectionStatus.ReadWarning(frame, token);
				if (warning == ConnectionStatus.Warning.Retrying) session.AwaitingReconnect = true;
				if (!session.AwaitingReconnect) return;

				// A login or loading screen can outlast the alert and the normal retry budget.
				bool ready = warning == ConnectionStatus.Warning.None &&
					(vision.Hero.Find(frame, new Rectangle(0, 0, frame.W, frame.H), token).HasValue ||
					 HeroEntry.FindClosed(frame, token).HasValue);
				readyFrames = ready ? readyFrames + 1 : 0;
				if (readyFrames >= 2)
				{
					session.AwaitingReconnect = false;
					Say("已连续两次确认英雄背包或入口，继续核对未完成操作。");
					return;
				}
			}
			Say(warning == ConnectionStatus.Warning.Retrying
				? "游戏服务器无响应，正在等待游戏自动重连。按 F9 可停止。"
				: "重连后等待英雄背包或入口稳定出现，暂不点击。如有登录提示请先处理，按 F9 可停止。");
			Wait(5000);
		}
	}

	private static ulong BagHash(Scene scene)
	{
		ulong num = 1469598103934665603uL;
		foreach (Rectangle item in scene.InventoryItems())
		{
			num = (num ^ scene.Frame.Hash(item)) * 1099511628211L;
		}
		return num;
	}

	internal string CheckInventoryScan()
	{
		game = GameVision.FindWindow();
		Point cursor = BackgroundControl.GetCursor();
		IntPtr foreground = BackgroundControl.GetForeground();
		virtualInput = ConnectBackground();
		try
		{
			HomeInventory();
			int num = InventoryScan.Walk(NeedHero, () => ScrollInventory(-1), delegate(Scene scene, int page)
			{
				report("segment=" + page + " offset=" + scene.InventoryOffset + " slots=" + scene.InventoryItems().Count + " end=" + scene.InventoryExpansion.HasValue);
				using (Bitmap bitmap = scene.Frame.Crop(new Rectangle(0, 0, scene.Frame.W, scene.Frame.H)))
				{
					bitmap.Save(Path.Combine(dir, "inventory-scan-" + page + ".png"), ImageFormat.Png);
				}
			}, token);
			HomeInventory();
			bool flag = cursor == BackgroundControl.GetCursor();
			bool flag2 = foreground == BackgroundControl.GetForeground();
			return "segments=" + num + " returned_to_top=True cursor_unchanged=" + flag + " foreground_unchanged=" + flag2 + "; no item actions";
		}
		finally
		{
			virtualInput.Dispose();
			virtualInput = null;
		}
	}

	internal string CheckEmptyCraftRecovery()
	{
		game = GameVision.FindWindow();
		Scene scene = See();
		ulong fingerprint;
		if (!CraftIdle.TryRead(vision, scene, token, out fingerprint))
		{
			throw new InvalidOperationException("当前魔方不是已确认的空闲画面，未进行恢复测试。");
		}
		CraftAttempt craftAttempt = new CraftAttempt(Grade.Uncommon, 123uL, new ulong[9] { 1uL, 2uL, 3uL, 4uL, 5uL, 6uL, 7uL, 8uL, 9uL });
		craftAttempt.MarkSubmitted(DateTime.UtcNow.AddMinutes(-2.0));
		session.PendingCraft = craftAttempt;
		int num = crafted;
		Stopwatch stopwatch = Stopwatch.StartNew();
		ResolvePendingCraft();
		if (session.PendingCraft != null || crafted != num || session.Capacity.Known || craftAttempt.Submissions != 1)
		{
			throw new InvalidOperationException("空闲恢复检查未通过。");
		}
		return "EMPTY_CRAFT_RECOVERY_PASS milliseconds=" + stopwatch.ElapsedMilliseconds + " confirmed_count_unchanged=True old_request_not_repeated=True inventory_rescan_required=True";
	}

	internal string CheckHeroRecovery()
	{
		game = GameVision.FindWindow();
		virtualInput = ConnectBackground();
		try
		{
			Scene scene = NeedHero();
			Template closeIcon = new Template("hero_toggle_open");
			for (int i = 0; i < 3; i++)
			{
				Park();
				Scene scene2 = NeedHero();
				Point? point = closeIcon.Find(scene2.Frame, new Rectangle(0, Math.Max(0, scene2.Frame.H - 170), scene2.Frame.W, Math.Min(170, scene2.Frame.H)), token);
				if (!point.HasValue)
				{
					throw new InvalidOperationException("未识别收起按钮，未开始测试。");
				}
				Point p = new Point(point.Value.X + closeIcon.P.W / 2, point.Value.Y + closeIcon.P.H / 2);
				Click(p, false, () => closeIcon.Matches(See().Frame, point.Value.X, point.Value.Y), true, null, false);
				if (!WaitForScene((Scene s) => !s.Hero.HasValue, 1500))
				{
					throw new InvalidOperationException("背包没有收起，测试未通过。");
				}
				Stopwatch stopwatch = Stopwatch.StartNew();
				if (i == 0)
				{
					virtualInput.Dispose();
					virtualInput = ConnectBackground();
				}
				NeedHero();
				report("HERO_RECOVERY_PASS cycle=" + (i + 1) + " milliseconds=" + stopwatch.ElapsedMilliseconds);
			}
			if (scene.Stash.HasValue)
			{
				EnsureStash();
			}
			if (scene.Cube.HasValue)
			{
				OpenCube();
			}
			return "背包连续三次收起后自动展开通过；未操作物品。";
		}
		finally
		{
			virtualInput.Dispose();
			virtualInput = null;
		}
	}

	internal string CheckBackground()
	{
		game = GameVision.FindWindow();
		virtualInput = ConnectBackground();
		try
		{
			return CheckBackgroundConnected();
		}
		finally
		{
			virtualInput.Dispose();
			virtualInput = null;
		}
	}

	private VirtualInput ConnectBackground()
	{
		if (backgroundLibrary != null)
		{
			return VirtualInput.Attach(game, token, backgroundLibrary);
		}
		return VirtualInput.Attach(game, token);
	}

	private string CheckBackgroundConnected()
	{
		game = GameVision.FindWindow();
		session.Prepare(game);
		session.BackgroundVerified = false;
		if (!background)
		{
			throw new InvalidOperationException("后台检测未配置。");
		}
		IntPtr foreground = BackgroundControl.GetForeground();
		if (foreground == game)
		{
			throw new InvalidOperationException("请在助手窗口点击检测，让游戏处于后台。");
		}
		Point cursor = BackgroundControl.GetCursor();
		Say("检测后台窗口画面；不会合成或转移物品。");
		Scene scene = NeedHero();
		Proof("后台采集检查");
		Rectangle? rectangle = BackgroundHoverSlot(scene);
		if (!rectangle.HasValue)
		{
			throw new InvalidOperationException("需要至少一个可见物品才能验证后台悬停。");
		}
		Park();
		Move(Center(rectangle.Value), 80);
		bool flag = false;
		Stopwatch stopwatch = Stopwatch.StartNew();
		while (stopwatch.ElapsedMilliseconds < 2000)
		{
			using (Bitmap b = Capture())
			{
				if (Recognition.TooltipBodies(new Pixels(b), token).Count > 0)
				{
					flag = true;
					break;
				}
			}
			Wait(60);
		}
		Park();
		if (!flag)
		{
			throw new InvalidOperationException("游戏未响应后台悬停。");
		}
		bool hasValue = NeedHero().Cube.HasValue;
		Say("悬停已响应，检测魔方开关后恢复原状态。");
		try
		{
			if (hasValue)
			{
				CloseCube();
				OpenCube();
			}
			else
			{
				OpenCube();
				CloseCube();
			}
		}
		finally
		{
			if (!token.IsCancellationRequested)
			{
				bool hasValue2 = See().Cube.HasValue;
				if (hasValue && !hasValue2)
				{
					OpenCube();
				}
				if (!hasValue && hasValue2)
				{
					CloseCube();
				}
			}
		}
		IntPtr foreground2 = BackgroundControl.GetForeground();
		Point cursor2 = BackgroundControl.GetCursor();
		File.AppendAllText(Path.Combine(dir, "后台检测记录.txt"), string.Concat(DateTimeOffset.Now.ToString("O"), " cursor=", cursor, " -> ", cursor2, " foreground=", foreground, " -> ", foreground2, Environment.NewLine));
		if (foreground2 != foreground || cursor2 != cursor)
		{
			throw new InvalidOperationException("检测期间前台窗口或鼠标位置改变，未启用后台。请保持鼠标不动重试。");
		}
		session.BackgroundVerified = true;
		session.InvalidateBag();
		return "后台虚拟鼠标、悬停和点击均通过。可勾选后台模式，系统鼠标可继续工作；游戏窗口需保持非最小化。";
	}

	// A partially scrolled first row can put its centre on the viewport border.
	private static Rectangle? BackgroundHoverSlot(Scene scene)
	{
		foreach (Rectangle slot in scene.InventoryItems())
		{
			Grade grade = Recognition.Quality(scene.Frame, slot);
			if (grade != Grade.Empty && grade != Grade.Unknown)
				return slot;
		}
		return null;
	}

	internal string ReadOneItem()
	{
		game = GameVision.FindWindow();
		if (!background)
		{
			InputV2.Focus(game);
		}
		Scene scene = NeedHero();
		Park();
		for (int i = 0; i < 21; i++)
		{
			Rectangle rectangle = scene.InventorySlot(i);
			if (Recognition.Quality(scene.Frame, rectangle) != Grade.Empty)
			{
				try
				{
					return HoverText(rectangle, false);
				}
				finally
				{
					Park();
				}
			}
		}
		throw new InvalidOperationException("没有可见物品。");
	}

	internal string Preview()
	{
		game = GameVision.FindWindow();
		Scene scene = See();
		Grade grade;
		ulong hash;
		return "英雄背包：" + scene.Hero.HasValue + "\u3000仓库：" + scene.Stash.HasValue + "\u3000魔方：" + scene.Cube.HasValue + "\r\n合成检查：" + (vision.CubeGuard(scene, allowed, out grade, out hash) ?? "背景符合；执行前还需复核配方和材料内容");
	}

	internal string ReadWarehouseTarget(Rectangle P_0)
	{
		return HoverTextCore(P_0, false, 3);
	}

	private string HoverText(Rectangle r, [Optional] bool acceptEquipmentWithoutGrade)
	{
		return HoverTextCore(r, acceptEquipmentWithoutGrade, 0);
	}

	private static int ReadCorrosionBalance(Scene P_0)
	{
		return CorrosionPollution.Read(P_0.Frame.Data, P_0.Frame.W, P_0.Frame.H, P_0.Cube.GetValueOrDefault(), TextReader.Read);
	}

	private static bool ObserveCorrosionReceipt(CorrosionAttempt batch, DateTime now, bool empty, Scene scene, GameRobot robot)
	{
		bool idle = empty && robot.CorrosionBackpackOnly(scene);
		// Track the cube independently so a stable but unverified attempt can
		// retire without authorising a second click or claiming consumption.
		bool matches = batch.Receipt.MatchInFrame(batch.SubmittedUtc, now, robot.InCorrosion(scene),
			scene.Cube, idle, idle ? ReadCorrosionBalance(scene) : -1, scene.Frame.Data, scene.Frame.W, scene.Frame.H);
		return batch.ObserveEmpty(now, matches && batch.SameBag(scene, BagHash(scene)));
	}

	private void FinishUnverifiedCorrosion(CorrosionAttempt P_0, Scene P_1, DateTime P_2)
	{
		if (session.PendingCorrosion == P_0)
		{
			string text = P_0.Receipt.FinishUnverified(P_2, P_0.Count, P_0.MaterialsHash, ref session.UnverifiedCorrosionBatches, ref session.UnverifiedCorrosionCount, CorrosionSlots(P_1).Count, P_1.Frame.Data, P_1.Frame.W, P_1.Frame.H);
			session.PendingCorrosion = null;
			session.NeedsSort = true;
			session.Capacity.BeginScan();
			session.InvalidateBag();
			session.CorrosionRetryAfterUtc = P_2.AddSeconds(60.0);
			Say(text);
		}
	}

	private void BeginFreshCorrosionScan(Scene P_0, DateTime P_1)
	{
		if (session.PendingCorrosion == null && !(P_1 < session.CorrosionRetryAfterUtc) && CorrosionBackpackOnly(P_0) && CorrosionSlots(P_0).Count == 0)
		{
			session.UnverifiedCorrosionBatches = null;
			session.UpdateWatch();
		}
	}

	private bool CubeBusy()
	{
		return session.PendingCraft != null || session.PendingCorrosion != null || session.CubeReturnPending || session.SpecialModePending;
	}

	private bool CanScheduleChest()
	{
		return collectChests && !CubeBusy();
	}

	private bool KeepProductionPage(Scene scene)
	{
		if (!CubeModeMenu.IsProduction(scene)) return false;
		if (CubeBusy()) throw new RetryableOperationException("魔方有待核对操作，请从制作切回原页面。");
		session.NeedsSort = true;
		if (collectChests && DateTime.UtcNow >= session.SpaceRetryAfterUtc && ChestLocator.Find(scene.Frame, token) != null)
		{
			// A normal inventory pass closes the cube for storage. Measure space only.
			int measureOnly = 2;
			ScanInventory(ref measureOnly);
			if (CubeModeMenu.IsProduction(NeedHero())) OpenWithMeasuredSpace();
			session.SpaceRetryAfterUtc = session.Capacity.CanOpenChest ? DateTime.MinValue : DateTime.UtcNow.AddSeconds(15);
		}
		Say("保留魔方制作配方，暂停合成、腐蚀和入库。切回合成后自动恢复。" +
			(!collectChests ? "" : session.Capacity.Known && !session.Capacity.CanOpenChest ? "空位不足，保留箱子。" : "有足够空位时继续开箱。"));
		return true;
	}

	private void OpenWithMeasuredSpace()
	{
		if (CanScheduleChest() && session.Capacity.CanOpenChest)
		{
			OpenChests();
		}
	}

	private bool StoreWanted(bool prioritizeSpace = false)
	{
		int mode = 1;
		bool result = ScanInventory(ref mode);
		// A reward interrupted the first pass. If it cannot fit, try one
		// allowed batch before the potentially long, per-item OCR pass.
		if (prioritizeSpace && mode == 2 && session.Capacity.Known && !session.Capacity.CanOpenChest &&
			CanScheduleChest() && allowed.Any(enabled => enabled))
		{
			Say("已发现宝箱，背包仅余 " + session.Capacity.FreeSlots + " 格，先尝试合成一批腾出空位。");
			int before = crafted;
			Synthesize();
			if (crafted > before)
			{
				int measureOnly = 2;
				ScanInventory(ref measureOnly);
			}
		}
		OpenWithMeasuredSpace();
		if (mode == 2)
		{
			mode = 0;
			result = ScanInventory(ref mode);
			OpenWithMeasuredSpace();
		}
		return result;
	}

	private bool RefreshSpaceAfterReturn()
	{
		Say("本批未合成，重新核对背包空位。");
		int mode = 2;
		ScanInventory(ref mode);
		OpenWithMeasuredSpace();
		return false;
	}
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

internal sealed class Recognition
{
	private readonly CancellationToken cancellation;

	private readonly PanelLocationCache heroLocation = new PanelLocationCache();

	private readonly PanelLocationCache cubeLocation = new PanelLocationCache();

	private readonly PanelLocationCache stashLocation = new PanelLocationCache();

	private static readonly HashSet<int> GreenPalette = LoadPalette("green");

	private static readonly HashSet<int> BluePalette = LoadPalette("blue");

	internal readonly Template Hero = new Template("hero");

	internal readonly Template Cube = new Template("cube");

	internal readonly Template Stash = new Template("stash");

	internal readonly Template Synthesis = new Template("synthesis");

	internal readonly Template Equipment = new Template("equipment");

	internal readonly Template Unchecked = new Template("unchecked");

	internal readonly Template EquipmentReady = new Template("equipment_ready");

	private readonly Template empty = new Template("empty_slot");

	private readonly Template inventoryExpand = new Template("inventory_expand");

	private int inventoryOffset;

	private int[] gridSeparator;

	internal readonly GradeGlyph[] GradeLabels = new GradeGlyph[3]
	{
		new GradeGlyph("grade-common", Grade.Common),
		new GradeGlyph("grade-uncommon", Grade.Uncommon),
		new GradeGlyph("grade-rare", Grade.Rare)
	};

	private readonly GradeGlyph legendaryLabel = new GradeGlyph("grade-legendary", Grade.Legendary);

	private ulong lastRecipeHash;

	private Grade lastRecipeGrade = Grade.Unknown;

	internal readonly Template[] Chests = new Template[2]
	{
		new Template("blue_chest"),
		new Template("brown_chest")
	};

	internal static readonly Grade[] AllGrades = new Grade[10]
	{
		Grade.Common,
		Grade.Uncommon,
		Grade.Rare,
		Grade.Legendary,
		Grade.Immortal,
		Grade.Arcana,
		Grade.Beyond,
		Grade.Celestial,
		Grade.Divine,
		Grade.Cosmic
	};

	internal readonly Template EquipmentBright = new Template("equipment_bright");

	private readonly Template brightHover;

	internal int FullPanelSearchCount
	{
		get
		{
			return heroLocation.FullSearchCount + cubeLocation.FullSearchCount + stashLocation.FullSearchCount;
		}
	}

	internal Recognition()
		: this(CancellationToken.None)
	{
	}

	internal Recognition(CancellationToken cancellation)
	{
		this.cancellation = cancellation;
		brightHover = BrightHoverTemplate();
	}

	// The sword tint and the hover background vary independently. Compose
	// the missing fourth state only where the two changes do not overlap.
	private Template BrightHoverTemplate()
	{
		Pixels normal = Equipment.P, bright = EquipmentBright.P, hover = EquipmentReady.P;
		if (normal.W != bright.W || normal.H != bright.H || normal.W != hover.W || normal.H != hover.H)
			return null;
		var combined = new Template("equipment_ready");
		for (int i = 0; i < normal.Data.Length; i += 4)
		{
			if (normal.Data[i] == bright.Data[i] && normal.Data[i+1] == bright.Data[i+1] &&
				normal.Data[i+2] == bright.Data[i+2]) continue;
			if (normal.Data[i] != hover.Data[i] || normal.Data[i+1] != hover.Data[i+1] ||
				normal.Data[i+2] != hover.Data[i+2]) return null;
			Array.Copy(bright.Data, i, combined.P.Data, i, 3);
		}
		return combined;
	}

	internal bool AutofillEquipment(Pixels frame, Point p)
	{
		return IsEquipment(frame, p) || (brightHover != null && brightHover.Matches(frame, p.X + 48, p.Y + 281));
	}

	internal void InvalidateLayout()
	{
		heroLocation.Invalidate();
		cubeLocation.Invalidate();
		stashLocation.Invalidate();
	}

	private static HashSet<int> LoadPalette(string name)
	{
		return new HashSet<int>(from x in File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", name + "-palette.txt"))
			where x.Length > 0
			select Convert.ToInt32(x, 16));
	}

	internal bool IsEquipment(Pixels frame, Point p)
	{
		if (!Equipment.Matches(frame, p.X + 48, p.Y + 281) && !EquipmentReady.Matches(frame, p.X + 48, p.Y + 281))
		{
			return EquipmentBright.Matches(frame, p.X + 48, p.Y + 281);
		}
		return true;
	}

	internal bool CalibrateInventoryGrid(Scene top)
	{
		gridSeparator = null;
		if (top == null || !top.Hero.HasValue || top.Frame == null)
		{
			return false;
		}
		Point value = top.Hero.Value;
		Rectangle rectangle = new Rectangle(value.X + 21, value.Y + 252, 276, 4);
		if (!top.InventoryViewport.Contains(rectangle) || !top.Frame.Contains(rectangle))
		{
			return false;
		}
		int[] array = new int[1656];
		int num = 0;
		int num2 = 0;
		for (int i = rectangle.Top; i < rectangle.Bottom; i++)
		{
			for (int j = rectangle.Left; j < rectangle.Right; j += 2)
			{
				int num3 = top.Frame.R(j, i);
				int num4 = top.Frame.G(j, i);
				int num5 = top.Frame.B(j, i);
				array[num++] = num3;
				array[num++] = num4;
				array[num++] = num5;
				int num6 = (num3 + num4 + num5) / 3;
				if (Math.Max(num3, Math.Max(num4, num5)) - Math.Min(num3, Math.Min(num4, num5)) <= 12 && num6 >= 20 && num6 <= 80)
				{
					num2++;
				}
			}
		}
		if ((double)num2 < 524.4)
		{
			return false;
		}
		gridSeparator = array;
		inventoryOffset = 0;
		top.InventoryOffset = 0;
		top.InventoryGridKnown = true;
		return true;
	}

	private void FindInventoryExpansion(Scene scene)
	{
		if (!scene.InventoryGridKnown)
		{
			return;
		}
		foreach (Rectangle item in scene.VisibleInventorySlots())
		{
			if (inventoryExpand.Matches(scene.Frame, item.X + 2, item.Y + 2))
			{
				scene.InventoryExpansion = item;
				break;
			}
		}
	}

	private bool TryInventoryGridPhase(Scene scene, out int phase)
	{
		phase = 0;
		if (gridSeparator == null || !scene.Hero.HasValue)
		{
			return false;
		}
		Point value = scene.Hero.Value;
		Rectangle inventoryViewport = scene.InventoryViewport;
		double num = double.PositiveInfinity;
		double num2 = double.PositiveInfinity;
		double num3 = double.PositiveInfinity;
		for (int i = -20; i < 20; i++)
		{
			cancellation.ThrowIfCancellationRequested();
			double num4 = double.PositiveInfinity;
			double num5 = double.PositiveInfinity;
			for (int j = -1; j <= 3; j++)
			{
				Rectangle rectangle = new Rectangle(value.X + 21, value.Y + 252 + i + j * 40, 276, 4);
				if (inventoryViewport.Contains(rectangle) && scene.Frame.Contains(rectangle))
				{
					double num6 = GridStripError(scene.Frame, rectangle);
					if (num6 < num4)
					{
						num5 = num4;
						num4 = num6;
					}
					else if (num6 < num5)
					{
						num5 = num6;
					}
				}
			}
			if (!double.IsPositiveInfinity(num5))
			{
				double num7 = (num4 + num5) / 2.0;
				if (num7 < num)
				{
					num2 = num;
					num = num7;
					num3 = num5;
					phase = i;
				}
				else if (num7 < num2)
				{
					num2 = num7;
				}
			}
		}
		if (num3 <= 6.0)
		{
			return num2 - num >= 1.5;
		}
		return false;
	}

	private double GridStripError(Pixels frame, Rectangle strip)
	{
		long num = 0L;
		int num2 = 0;
		for (int i = strip.Top; i < strip.Bottom; i++)
		{
			for (int j = strip.Left; j < strip.Right; j += 2)
			{
				num += Math.Abs(frame.R(j, i) - gridSeparator[num2++]);
				num += Math.Abs(frame.G(j, i) - gridSeparator[num2++]);
				num += Math.Abs(frame.B(j, i) - gridSeparator[num2++]);
			}
		}
		return (double)num / (double)num2;
	}

	internal Scene Inspect(Bitmap bitmap)
	{
		cancellation.ThrowIfCancellationRequested();
		Pixels pixels = new Pixels(bitmap);
		Scene scene = new Scene(pixels);
		Point? point = heroLocation.Locate(Hero, pixels, cancellation);
		if (point.HasValue)
		{
			scene.Hero = new Point(point.Value.X - 108, point.Value.Y - 11);
		}
		point = cubeLocation.Locate(Cube, pixels, cancellation);
		if (point.HasValue)
		{
			scene.Cube = new Point(point.Value.X - 107, point.Value.Y - 11);
		}
		point = stashLocation.Locate(Stash, pixels, cancellation);
		if (point.HasValue)
		{
			scene.Stash = new Point(point.Value.X - 108, point.Value.Y - 11);
		}
		if (scene.Hero.HasValue)
		{
			int phase;
			if (TryInventoryGridPhase(scene, out phase))
			{
				inventoryOffset = phase;
				scene.InventoryOffset = inventoryOffset;
				scene.InventoryGridKnown = true;
				FindInventoryExpansion(scene);
				return scene;
			}
			Point value = scene.Hero.Value;
			double num = 4.0;
			int num2 = -1;
			for (int i = value.Y + 213; i <= value.Y + 300; i++)
			{
				if ((i & 0xF) == 0)
				{
					cancellation.ThrowIfCancellationRequested();
				}
				for (int j = 0; j < 7; j++)
				{
					int num3 = value.X + 21 + j * 40;
					if (!pixels.Contains(new Rectangle(num3, i, 32, 32)))
					{
						continue;
					}
					int num4 = 0;
					int num5 = 0;
					for (int k = 1; k < 32; k += 2)
					{
						for (int l = 1; l < 32; l += 2)
						{
							num4 += Math.Abs(empty.P.R(l, k) - pixels.R(num3 + l, i + k)) + Math.Abs(empty.P.G(l, k) - pixels.G(num3 + l, i + k)) + Math.Abs(empty.P.B(l, k) - pixels.B(num3 + l, i + k));
							num5 += 3;
						}
					}
					double num6 = (double)num4 / (double)num5;
					if (num6 < num)
					{
						num = num6;
						num2 = i;
					}
				}
			}
			if (num2 >= 0)
			{
				scene.InventoryGridKnown = true;
				inventoryOffset = (num2 - (value.Y + 216)) % 40;
				if (inventoryOffset >= 20)
				{
					inventoryOffset -= 40;
				}
				if (Math.Abs(inventoryOffset) <= 2)
				{
					inventoryOffset = 0;
				}
			}
			scene.InventoryOffset = inventoryOffset;
			FindInventoryExpansion(scene);
		}
		return scene;
	}

	internal static Grade Quality(Pixels f, Rectangle box)
	{
		if (!f.Contains(box))
		{
			return Grade.Unknown;
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = 0;
		for (int i = 2; i < 32; i++)
		{
			for (int j = 2; j < 34; j++)
			{
				if (j < 6 || j > 29 || i < 6)
				{
					int num8 = f.R(box.X + j, box.Y + i);
					int num9 = f.G(box.X + j, box.Y + i);
					int num10 = f.B(box.X + j, box.Y + i);
					num7++;
					if (num8 == num9 && num9 == num10 && (num8 == 45 || num8 == 47))
					{
						num++;
					}
					int item = num8 * 65536 + num9 * 256 + num10;
					if (GreenPalette.Contains(item))
					{
						num2++;
					}
					if (BluePalette.Contains(item))
					{
						num3++;
					}
					if (num8 < 35 && num9 < 35 && num10 < 35)
					{
						num4++;
					}
					if (num8 >= 95 && num8 < 240 && num9 >= 35 && num9 < 130 && num10 < 18)
					{
						num5++;
					}
					if ((num8 > 70 && num10 > 50 && (double)num8 > (double)num9 * 1.5 && (double)num10 > (double)num9 * 1.5) || (num8 > 100 && num9 < 60 && num10 < 60 && (num8 != 255 || num9 != 0 || num10 != 8)))
					{
						num6++;
					}
				}
			}
		}
		int num11 = Math.Max(num5, num6);
		if (num >= 65 && num2 < 8 && num3 < 8 && num11 < 15)
		{
			return Grade.Common;
		}
		if (num2 >= 45 && num2 > num * 2 && num2 > num3 * 2 && num2 > num11 * 2)
		{
			return Grade.Uncommon;
		}
		if (num3 >= 45 && num3 > num * 2 && num3 > num2 * 2 && num3 > num11 * 2)
		{
			return Grade.Rare;
		}
		if (num5 >= 22 || num6 >= 35)
		{
			return Grade.Higher;
		}
		if ((double)num4 >= (double)num7 * 0.88)
		{
			return Grade.Empty;
		}
		return Grade.Unknown;
	}

	internal static bool EmptyMaterial(Pixels frame, Rectangle slot)
	{
		if (!frame.Contains(slot))
		{
			return false;
		}
		for (int i = slot.Y + 6; i < slot.Y + 30; i++)
		{
			for (int j = slot.X + 6; j < slot.X + 30; j++)
			{
				if (frame.R(j, i) >= 35 || frame.G(j, i) >= 35 || frame.B(j, i) >= 35)
				{
					return false;
				}
			}
		}
		return true;
	}

	internal string CubeGuard(Scene s, bool[] enabled, out Grade grade, out ulong hash)
	{
		grade = Grade.Unknown;
		hash = 0uL;
		if (!s.Cube.HasValue)
		{
			return "未识别魔方面板";
		}
		Point value = s.Cube.Value;
		if (!Synthesis.Matches(s.Frame, value.X + 72, value.Y + 59) || !IsEquipment(s.Frame, value))
		{
			return "魔方不是装备合成页面";
		}
		if (!WarehouseChoice.BackpackOnly(s.Frame, value, Unchecked))
		{
			return "未能确认包含仓库物品已关闭";
		}
		return CheckIngredients(s, enabled, out grade, out hash);
	}

	// Match the left knob and 单次 caption together, or the two known
	// pre-toggle backgrounds. Unknown modes must not consume another batch.
	internal static bool SingleBatch(Pixels frame, Point cube)
	{
		ulong mode = frame.Hash(new Rectangle(cube.X + 185, cube.Y + 321, 86, 16));
		// Returning from corrosion can light the knob without changing the caption.
		if (mode == 528385496215612772UL || mode == 12450386094823758720UL) return true;
		return mode == 18183405162949122294UL || mode == 6324628072163823777UL;
	}

	// Category and source are checked separately before calling this common
	// nine-slot check. Never use a material preference to admit equipment.
	internal string CheckIngredients(Scene s, bool[] enabled, out Grade grade, out ulong hash)
	{
		Point value = s.Cube.Value;
		grade = Grade.Unknown;
		hash = 0;
		if (!SingleBatch(s.Frame, value)) return "未确认单次合成模式，请检查魔方右下角开关";
		Grade grade2 = Grade.Unknown;
		int num = 0;
		do
		{
			if (EmptyMaterial(s.Frame, Scene.Material(value, num)))
			{
				return "材料不足 9 件";
			}
			num++;
		}
		while (num < 9);
		bool flag = false;
		for (int i = 0; i < 9; i++)
		{
			Rectangle rectangle = Scene.Material(value, i);
			Grade grade3 = Quality(s.Frame, rectangle);
			if ((grade3 == Grade.Unknown || grade3 == Grade.Higher) && CubeSlotBackground.IsCommon(s.Frame.Data, s.Frame.W, s.Frame.H, rectangle, GreenPalette, BluePalette) && RecipeAgrees(s, Grade.Common))
			{
				grade3 = Grade.Common;
			}
			switch (grade3)
			{
			case Grade.Empty:
				return "材料不足 9 件";
			case Grade.Higher:
				if (!AllGrades.Any((Grade g) => IsConcreteHighGrade(g) && IsAllowed(enabled, g)))
				{
					return "高品质合成未开启";
				}
				if (!flag)
				{
					grade2 = HighRecipeGrade(s);
					flag = true;
				}
				if (!IsConcreteHighGrade(grade2))
				{
					return "未能确认高品质材料对应的具体源配方";
				}
				grade3 = grade2;
				break;
			}
			if (!IsAllowed(enabled, grade3))
			{
				return ((grade3 != Grade.Unknown) ? "材料品质未获允许（槽 " : "未识别材料品质（槽 ") + (i + 1) + "）";
			}
			if (i == 0)
			{
				grade = grade3;
			}
			else if (grade3 != grade)
			{
				return "材料品质不一致";
			}
			hash = hash * 31 + s.Frame.Hash(rectangle);
		}
		return null;
	}

	internal static bool IsAllowed(bool[] enabled, Grade g)
	{
		int num = (int)(g - 1);
		if (enabled != null && CanSynthesizeGrade(g) && num >= 0 && num < enabled.Length)
		{
			return enabled[num];
		}
		return false;
	}

	internal static bool[] DefaultGrades()
	{
		return new bool[9] { true, true, true, false, false, false, false, false, false };
	}

	internal static bool IsConcreteHighGrade(Grade grade)
	{
		if (grade >= Grade.Legendary)
		{
			return grade <= Grade.Cosmic;
		}
		return false;
	}

	internal static bool CanSynthesizeGrade(Grade grade)
	{
		if (grade >= Grade.Common)
		{
			return grade <= Grade.Divine;
		}
		return false;
	}

	private Grade HighRecipeGrade(Scene s)
	{
		if (!s.Cube.HasValue)
		{
			return Grade.Unknown;
		}
		if (legendaryLabel.Matches(s))
		{
			return Grade.Legendary;
		}
		Point value = s.Cube.Value;
		Rectangle r = new Rectangle(value.X + 27, value.Y + 377, 267, 23);
		if (!s.Frame.Contains(r))
		{
			return Grade.Unknown;
		}
		ulong num = s.Frame.Hash(r);
		if (num == lastRecipeHash)
		{
			return lastRecipeGrade;
		}
		using (Bitmap crop = s.Frame.Crop(r))
		{
			lastRecipeGrade = ParseHighRecipe(ReadLarge(crop, cancellation));
		}
		lastRecipeHash = num;
		return lastRecipeGrade;
	}

	internal static Grade ParseHighRecipe(string text)
	{
		string input = Compact(text);
		MatchCollection matchCollection = Regex.Matches(input, "相同等级[\\[【(（]?(?<grade>[\\u4e00-\\u9fff]{1,8})[\\]】)）]?(?:概率|几率)");
		if (matchCollection.Count == 0 || matchCollection.Count != Regex.Matches(input, "相同等级").Count)
		{
			return Grade.Unknown;
		}
		Grade grade = Grade.Unknown;
		foreach (Match item in matchCollection)
		{
			string name = item.Groups["grade"].Value;
			Grade grade2 = AllGrades.FirstOrDefault((Grade g) => name == GradeName(g) || name == GradeName(g).Replace("级", ""));
			if (!IsConcreteHighGrade(grade2))
			{
				return Grade.Unknown;
			}
			if (grade != Grade.Unknown && grade != grade2)
			{
				return Grade.Unknown;
			}
			grade = grade2;
		}
		return grade;
	}

	internal bool RecipeAgrees(Scene s, Grade g)
	{
		if (!CanSynthesizeGrade(g))
		{
			return false;
		}
		if (g < Grade.Common || g > Grade.Rare)
		{
			if (IsConcreteHighGrade(g))
			{
				return HighRecipeGrade(s) == g;
			}
			return false;
		}
		return GradeLabels[(int)(g - 1)].Matches(s);
	}

	internal static string Compact(string s)
	{
		return Regex.Replace(s ?? "", "\\s+", "").Replace("級", "级").Replace("傳", "传")
			.Replace("見", "见")
			.Replace("寶", "宝")
			.Replace("聖", "圣");
	}

	internal static string GradeName(Grade grade)
	{
		switch (grade)
		{
		default:
			return "未知";
		case Grade.Cosmic:
			return "宇宙级";
		case Grade.Divine:
			return "神圣级";
		case Grade.Celestial:
			return "天界级";
		case Grade.Beyond:
			return "超凡级";
		case Grade.Arcana:
			return "至宝级";
		case Grade.Immortal:
			return "不朽级";
		case Grade.Legendary:
			return "传奇级";
		case Grade.Rare:
			return "稀有级";
		case Grade.Uncommon:
			return "罕见级";
		case Grade.Common:
			return "普通级";
		}
	}

	internal static Grade TooltipGrade(string text)
	{
		string text2 = Compact(text);
		Grade grade = Grade.Unknown;
		Grade[] allGrades = AllGrades;
		foreach (Grade grade2 in allGrades)
		{
			if (text2.Contains(GradeName(grade2)))
			{
				if (grade != Grade.Unknown)
				{
					return Grade.Unknown;
				}
				grade = grade2;
			}
		}
		return grade;
	}

	internal static bool IsMaterial(string text)
	{
		return MaterialRecognitionFix.IsMaterial(text);
	}

	internal static bool HighItemsAgree(IList<string> texts, Grade grade)
	{
		if (!IsConcreteHighGrade(grade) || texts.Count != 9)
		{
			return false;
		}
		foreach (string text in texts)
		{
			if (TooltipGrade(text) != grade || IsMaterial(text))
			{
				return false;
			}
		}
		return true;
	}

	internal static bool IsWantedEquipment(string text)
	{
		string text2 = Compact(text);
		Grade grade = TooltipGrade(text);
		if (IsMaterial(text) || (grade != Grade.Legendary && grade != Grade.Immortal))
		{
			return false;
		}
		int num = text2.IndexOf("传奇级");
		if (num < 0)
		{
			num = text2.IndexOf("不朽级");
		}
		string title = text2.Substring(0, num);
		return EquipmentRules.IsWeaponOrArmor(title);
	}

	// One scratch mask per worker. Never retain a frame or its detected panels.
	[ThreadStatic]
	private static bool[] tooltipVisited;

	internal static List<Rectangle> TooltipBodies(Pixels f)
	{
		return TooltipBodies(f, CancellationToken.None);
	}

	internal static List<Rectangle> TooltipBodies(Pixels f, CancellationToken cancellation)
	{
		return FindTooltipBodies(f, cancellation, false);
	}

	internal static List<Rectangle> MaterialTooltipBodies(Pixels f, CancellationToken cancellation)
	{
		return FindTooltipBodies(f, cancellation, true);
	}

	private static List<Rectangle> FindTooltipBodies(Pixels f, CancellationToken cancellation, bool material)
	{
		cancellation.ThrowIfCancellationRequested();
		int size = checked(f.W * f.H);
		if (tooltipVisited == null || tooltipVisited.Length < size)
			tooltipVisited = new bool[size];
		else
			Array.Clear(tooltipVisited, 0, size);
		bool[] array = tooltipVisited;
		List<Rectangle> list = new List<Rectangle>();
		Queue<int> queue = new Queue<int>();
		for (int i = 0; i < f.H; i++)
		{
			if ((i & 0xF) == 0)
			{
				cancellation.ThrowIfCancellationRequested();
			}
			for (int j = 0; j < f.W; j++)
			{
				int num = i * f.W + j;
				if (array[num] || f.R(j, i) > 35 || f.G(j, i) > 35 || f.B(j, i) > 35)
				{
					continue;
				}
				int num2 = j;
				int num3 = j;
				int num4 = i;
				int num5 = i;
				int num6 = 0;
				array[num] = true;
				queue.Enqueue(num);
				while (queue.Count > 0)
				{
					if ((num6 & 0xFFF) == 0)
					{
						cancellation.ThrowIfCancellationRequested();
					}
					int num7 = queue.Dequeue();
					int num8 = num7 % f.W;
					int num9 = num7 / f.W;
					num6++;
					num2 = Math.Min(num8, num2);
					num3 = Math.Max(num8, num3);
					num4 = Math.Min(num9, num4);
					num5 = Math.Max(num9, num5);
					for (int k = 0; k < 4; k++)
					{
						int num10;
						switch (k)
						{
						default:
							num10 = 0;
							break;
						case 1:
							num10 = 1;
							break;
						case 0:
							num10 = -1;
							break;
						}
						int num11 = num8 + num10;
						int num12;
						switch (k)
						{
						default:
							num12 = 0;
							break;
						case 3:
							num12 = 1;
							break;
						case 2:
							num12 = -1;
							break;
						}
						int num13 = num9 + num12;
						if (num11 >= 0 && num13 >= 0 && num11 < f.W && num13 < f.H)
						{
							int num14 = num13 * f.W + num11;
							if (!array[num14] && f.R(num11, num13) <= 35 && f.G(num11, num13) <= 35 && f.B(num11, num13) <= 35)
							{
								array[num14] = true;
								queue.Enqueue(num14);
							}
						}
					}
				}
				int num15 = num3 - num2 + 1;
				int num16 = num5 - num4 + 1;
				// An inscription scroll with its effects list has a 212 x 426 body.
				int maxHeight = material && num15 == 212 ? 460 : 420;
				if (num15 >= 175 && num15 <= 285 && num16 >= 10 && num16 <= maxHeight && (double)num6 > (double)(num15 * num16) * 0.25)
				{
					list.Add(new Rectangle(num2, num4, num15, num16));
				}
			}
		}
		bool flag = true;
		while (flag)
		{
			flag = false;
			for (int l = 0; l < list.Count; l++)
			{
				if (flag)
				{
					break;
				}
				for (int m = l + 1; m < list.Count; m++)
				{
					Rectangle a = list[l];
					Rectangle b = list[m];
					if (Math.Abs(a.Left + a.Right - (b.Left + b.Right)) < 24 && a.Top <= b.Bottom + 45 && b.Top <= a.Bottom + 45)
					{
						list[l] = Rectangle.Union(a, b);
						list.RemoveAt(m);
						flag = true;
						break;
					}
				}
			}
		}
		return (from r in list
			where r.Height >= 40
			select Rectangle.FromLTRB(Math.Max(0, r.Left - 4), Math.Max(0, r.Top - 6), Math.Min(f.W, r.Right + 4), Math.Min(f.H, r.Bottom + 42)) into r
			orderby r.X
			select r).ToList();
	}

	private static string ReadLarge(Bitmap crop)
	{
		return ReadLarge(crop, CancellationToken.None);
	}

	internal static string ReadLarge(Bitmap crop, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		using (Bitmap bitmap = new Bitmap(crop.Width * 2, crop.Height * 2, PixelFormat.Format32bppArgb))
		{
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
				graphics.DrawImage(crop, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
			}
			return TextReader.Read(bitmap, cancellation);
		}
	}

	internal static string ReadSelectedTooltip(Bitmap b)
	{
		return ReadSelectedTooltip(b, CancellationToken.None);
	}

	internal static string ReadSelectedTooltip(Bitmap b, CancellationToken cancellation)
	{
		return ReadSelectedTooltip(b, cancellation, false);
	}

	internal static bool HasEquipmentStats(string text)
	{
		if (IsMaterial(text))
		{
			return false;
		}
		string text2 = Compact(text);
		if (!text2.Contains("攻击伤害") || !text2.Contains("每秒攻击"))
		{
			if (text2.Contains("防御力"))
			{
				if (!text2.Contains("固有属性"))
				{
					return text2.Contains("需要等级");
				}
				return true;
			}
			return false;
		}
		return true;
	}

	internal static string ReadSelectedTooltipCore(Bitmap b, CancellationToken cancellation, bool acceptEquipmentWithoutGrade, int corrosionSource)
	{
		cancellation.ThrowIfCancellationRequested();
		Pixels pixels = new Pixels(b);
		var bodies = corrosionSource == 4 ? MaterialTooltipBodies(pixels, cancellation) : TooltipBodies(pixels, cancellation);
		return ReadLocatedTooltip(b, bodies, cancellation, acceptEquipmentWithoutGrade, corrosionSource);
	}

	// The coloured header can lose glyphs when OCR sees the entire stat table.
	// Retry that line alone, preserving blue and green text as well as red.
	internal static string ReadItemLine(Bitmap crop, Rectangle source, CancellationToken token)
	{
		if (!new Rectangle(Point.Empty, crop.Size).Contains(source)) return "";
		using (var line = new Bitmap(source.Width * 2 + 12, source.Height * 2 + 12))
		{
			using (Graphics g = Graphics.FromImage(line))
			{
				g.Clear(Color.Black);
				g.DrawImage(crop, new Rectangle(6, 6, source.Width * 2, source.Height * 2), source, GraphicsUnit.Pixel);
			}
			for (int y = 0; y < line.Height; y++)
			for (int x = 0; x < line.Width; x++)
			{
				Color p = line.GetPixel(x, y);
				int k = 255 - Math.Min(255, Math.Max(p.R, Math.Max(p.G, p.B)) * 2);
				line.SetPixel(x, y, Color.FromArgb(k, k, k));
			}
			return Compact(ReadLarge(line, token));
		}
	}

	internal static string ReadLocatedTooltip(Bitmap b, List<Rectangle> list, CancellationToken cancellation, bool acceptEquipmentWithoutGrade, int corrosionSource)
	{
		cancellation.ThrowIfCancellationRequested();
		switch (corrosionSource)
		{
		case 5:
			// The 1.4 cube and inventory use the same right-button action marker.
			// Never take the title or grade from the adjacent EQUIPPED card.
			Rectangle target = CorrosionTooltipEvidence.StoragePanel(b, list);
			if (target.IsEmpty) throw new InvalidOperationException("未能读清魔方内的饰品提示。");
			using (Bitmap tile = b.Clone(target, PixelFormat.Format32bppArgb))
			{
				string title = ReadItemLine(tile, new Rectangle(8, 6, 204, 18), cancellation);
				if (!EquipmentRules.IsAccessory(title)) throw new InvalidOperationException("未能读清饰品名称。");
				string label = CorrosionTooltipEvidence.StorageGrade(tile);
				if (label == null) label = ReadItemLine(tile, new Rectangle(54, 34, 90, 18), cancellation);
				if (!AllGrades.Any(g => GradeName(g) == label))
				{
					Grade grade = TooltipGrade(ReadLarge(tile, cancellation));
					if (grade == Grade.Unknown) throw new InvalidOperationException("未能读清饰品品质。");
					label = GradeName(grade);
				}
				return title + "\n" + label;
			}
		case 4:
			if (list.Count != 1) throw new InvalidOperationException("未能读清单件材料提示。");
			using (Bitmap crop = b.Clone(list[0], PixelFormat.Format32bppArgb))
			{
				string material = ReadLarge(crop, cancellation);
				if (Regex.IsMatch(Compact(material), "已装备|EQUIP|需要等级|每秒攻击|固有属性", RegexOptions.IgnoreCase))
					throw new InvalidOperationException("未能读清材料身份，提示包含装备特征。");
				if (!IsMaterial(material))
				{
					string title = ReadItemLine(crop, new Rectangle(8, 6, 204, 18), cancellation);
					if (!IsMaterial(title))
					{
						// Full-panel OCR can turn 雕刻材料 into 雌刻材料. For an unfamiliar
						// name require both the opaque icon and the exact isolated caption.
						string header = Compact(material.Split('\n')[0]);
						if (title.Length == 0 || EquipmentRules.IsKnownEquipment(title) || EquipmentRules.IsKnownEquipment(header)
							|| EquipmentRules.IsWeaponOrArmor(title) || EquipmentRules.IsWeaponOrArmor(header)
							|| new Pixels(crop).Hash(new Rectangle(56, 57, 12, 8)) != 12546552966922269739UL
							|| ReadItemLine(crop, new Rectangle(54, 53, 130, 18), cancellation) != "雕刻材料")
							throw new InvalidOperationException("未能读清材料类别。");
						title += "\n雕刻材料";
					}
					material = title + "\n" + material;
				}
				string label = CorrosionTooltipEvidence.StorageGrade(crop);
				Grade ocr = TooltipGrade(material);
				if (label == null && ocr == Grade.Unknown)
				{
					string line = ReadItemLine(crop, new Rectangle(54, 34, 90, 18), cancellation);
					if (AllGrades.Any(g => GradeName(g) == line)) label = line;
				}
				if (label != null && ocr != Grade.Unknown && GradeName(ocr) != label)
					throw new InvalidOperationException("未能读清一致的材料品质。");
				return ocr == Grade.Unknown && label != null ? material + "\n" + label : material;
			}
		case 3:
			return WarehouseRouting.ReadTarget(b, list, cancellation);
		default:
			list = CorrosionTooltipEvidence.SelectPanelsForSource(b, list, corrosionSource);
			break;
		case 0:
			break;
		}
		foreach (Rectangle item in list)
		{
			cancellation.ThrowIfCancellationRequested();
			using (Bitmap crop = b.Clone(item, PixelFormat.Format32bppArgb))
			{
				string text = ReadLarge(crop, cancellation);
				if (corrosionSource == 1 || corrosionSource == 2)
				{
					// Keep the full read for negative evidence (lock, conflict, material).
					// A title or grade omitted by OCR must come from the same item card.
					string title = ReadItemLine(crop, new Rectangle(8, 6, 204, 18), cancellation);
					string header = Compact(text.Split('\n')[0]);
					if (!EquipmentRules.IsKnownEquipment(title) ||
						(EquipmentRules.IsKnownEquipment(header) && header != title)) continue;
					string label = CorrosionTooltipEvidence.StorageGrade(crop);
					if (label == null) label = ReadItemLine(crop, new Rectangle(54, 34, 90, 18), cancellation);
					if (!AllGrades.Any(g => GradeName(g) == label)) continue;
					text = title + "\n" + label + "\n" + text;
				}
				string text2 = text;
				if (Environment.GetEnvironmentVariable("TBH_VISION_DEBUG") == "1")
				{
					Console.WriteLine(string.Concat("OCR ", item, " ", text2));
				}
				if (Regex.IsMatch(Compact(text2), "E[A-Z0-9]{0,8}PPED|EQUIP", RegexOptions.IgnoreCase) || (TooltipGrade(text2) == Grade.Unknown && !IsMaterial(text2) && (!acceptEquipmentWithoutGrade || !HasEquipmentStats(text2))))
				{
					continue;
				}
				return text2;
			}
		}
		throw new InvalidOperationException("未能读清当前物品提示，未执行合成或入库。");
	}

	internal static string ReadSelectedTooltip(Bitmap b, CancellationToken cancellation, bool acceptEquipmentWithoutGrade)
	{
		return ReadSelectedTooltipCore(b, cancellation, acceptEquipmentWithoutGrade, 0);
	}
}

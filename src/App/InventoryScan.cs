using System;
using System.Drawing;
using System.Threading;

internal static class InventoryScan
{
	internal static Scene Home(Func<Scene> read, Func<int, Scene> scroll, Func<Scene, bool> calibrate, CancellationToken token)
	{
		Scene a = read();
		int num = 0;
		int num2 = 0;
		bool flag = false;
		for (int i = 0; i < 30; i++)
		{
			token.ThrowIfCancellationRequested();
			Scene scene = scroll(flag ? 1 : 10);
			num = (SameView(a, scene) ? (num + 1) : 0);
			if (num >= 2)
			{
				if (calibrate(scene))
				{
					return scene;
				}
				if (++num2 >= 3)
				{
					break;
				}
				flag = true;
				num = 0;
			}
			a = scene;
		}
		throw new InvalidOperationException("背包尚未确认到顶；小步滚动重试后仍无法校准，已保存背包定位失败画面。");
	}

	internal static void RequireGrid(Scene scene)
	{
		if (!scene.Hero.HasValue || !scene.InventoryGridKnown)
		{
			throw new InvalidOperationException("未确认滚动后的背包格子位置，已暂停；未操作该页物品。");
		}
	}

	internal static int Walk(Func<Scene> read, Func<Scene> next, Action<Scene, int> visit, CancellationToken token)
	{
		return WalkUntil(read, next, delegate(Scene page, int index)
		{
			visit(page, index);
			return false;
		}, token);
	}

	internal static int WalkUntil(Func<Scene> read, Func<Scene> next, Func<Scene, int, bool> complete, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		Scene scene = read();
		for (int i = 1; i <= 120; i++)
		{
			token.ThrowIfCancellationRequested();
			RequireGrid(scene);
			if (complete(scene, i)) return i;
			scene = read();
			RequireGrid(scene);
			if (scene.InventoryExpansion.HasValue)
			{
				return i;
			}
			Scene scene2 = next();
			if (SameView(scene, scene2))
			{
				scene2 = next();
				if (SameView(scene, scene2))
				{
					throw new InvalidOperationException("背包滚动未响应且未找到扩容标记，无法确认已扫描到底，已暂停。");
				}
			}
			scene = scene2;
		}
		throw new InvalidOperationException("背包扫描超过120段仍未找到末尾，已暂停。");
	}

	internal static bool SameView(Scene a, Scene b)
	{
		if (!a.Hero.HasValue || !b.Hero.HasValue)
		{
			return false;
		}
		Rectangle inventoryViewport = a.InventoryViewport;
		Rectangle inventoryViewport2 = b.InventoryViewport;
		if (!a.Frame.Contains(inventoryViewport) || !b.Frame.Contains(inventoryViewport2))
		{
			return false;
		}
		int num = 0;
		int num2 = 0;
		for (int i = 0; i < inventoryViewport.Height; i += 2)
		{
			for (int j = 0; j < inventoryViewport.Width; j += 2)
			{
				int x = inventoryViewport.X + j;
				int y = inventoryViewport.Y + i;
				int x2 = inventoryViewport2.X + j;
				int y2 = inventoryViewport2.Y + i;
				if (Math.Abs(a.Frame.R(x, y) - b.Frame.R(x2, y2)) > 12 || Math.Abs(a.Frame.G(x, y) - b.Frame.G(x2, y2)) > 12 || Math.Abs(a.Frame.B(x, y) - b.Frame.B(x2, y2)) > 12)
				{
					num++;
				}
				num2++;
			}
		}
		return num <= num2 / 100;
	}
}

using System.Collections.Generic;
using System.Drawing;

internal sealed class Scene
{
	internal Point? Hero;

	internal Point? Cube;

	internal Point? Stash;

	internal int InventoryOffset;

	internal bool InventoryGridKnown;

	internal Rectangle? InventoryExpansion;

	internal Pixels Frame;

	internal Point ParkingPoint
	{
		get
		{
			if (!Hero.HasValue)
			{
				return new Point(4, 4);
			}
			return new Point(Hero.Value.X + 165, Hero.Value.Y + 24);
		}
	}

	internal Rectangle InventoryViewport
	{
		get
		{
			if (!Hero.HasValue)
			{
				return Rectangle.Empty;
			}
			Point value = Hero.Value;
			return new Rectangle(value.X + 20, value.Y + 213, 282, 115);
		}
	}

	internal Scene(Pixels frame)
	{
		Frame = frame;
	}

	internal static Rectangle Inventory(Point h, int i)
	{
		return new Rectangle(h.X + 21 + i % 7 * 40, h.Y + 216 + i / 7 * 40, 36, 36);
	}

	internal Rectangle InventorySlot(int i)
	{
		Rectangle result = Inventory(Hero.Value, i);
		result.Offset(0, InventoryOffset);
		return result;
	}

	internal List<Rectangle> VisibleInventorySlots()
	{
		List<Rectangle> list = new List<Rectangle>();
		if (!Hero.HasValue)
		{
			return list;
		}
		Point value = Hero.Value;
		Rectangle inventoryViewport = InventoryViewport;
		for (int i = -1; i <= 3; i++)
		{
			for (int j = 0; j < 7; j++)
			{
				Rectangle rectangle = new Rectangle(value.X + 21 + j * 40, value.Y + 216 + InventoryOffset + i * 40, 36, 36);
				Rectangle rect = new Rectangle(rectangle.X + 2, rectangle.Y + 2, 32, 30);
				if (inventoryViewport.Contains(rect) && Frame.Contains(rectangle))
				{
					list.Add(rectangle);
				}
			}
		}
		return list;
	}

	internal List<Rectangle> InventoryItems()
	{
		List<Rectangle> list = new List<Rectangle>();
		foreach (Rectangle item in VisibleInventorySlots())
		{
			if (!InventoryExpansion.HasValue || !(item == InventoryExpansion.Value))
			{
				list.Add(item);
				continue;
			}
			break;
		}
		return list;
	}

	internal static Rectangle Material(Point c, int i)
	{
		return new Rectangle(c.X + 98 + i % 3 * 40, c.Y + 136 + i / 3 * 40, 36, 36);
	}
}

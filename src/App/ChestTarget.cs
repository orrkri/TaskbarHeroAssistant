using System.Drawing;

internal sealed class ChestTarget
{
	internal readonly Rectangle Bounds;

	internal readonly string Kind;

	private readonly Template icon;

	private readonly Point iconPosition;

	private readonly bool wideLid;

	internal ChestTarget(Template template, Point position, int left, int top, string kind, bool wide = false)
	{
		icon = template;
		iconPosition = position;
		Kind = kind;
		wideLid = wide;
		Bounds = new Rectangle(position.X - left, position.Y - top, 56, 38);
	}

	internal bool Matches(Pixels frame)
	{
		if (frame != null && ChestLocator.IsBattleBubble(frame, Bounds, wideLid))
		{
			return BossChestFinder.Matches(icon, frame, iconPosition.X, iconPosition.Y);
		}
		return false;
	}
}

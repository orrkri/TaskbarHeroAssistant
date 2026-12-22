using System.Drawing;

internal static class CubeModeMenu
{
	private static readonly Template Synthesis = new Template("synthesis_menu");

	private static readonly Template Corrosion = new Template("corrosion_menu");

	internal static bool IsProduction(Scene scene)
	{
		// The anvil and 制作 label identify a recipe page, never an empty grid.
		if (scene == null || !scene.Cube.HasValue) return false;
		Point c = scene.Cube.Value;
		return scene.Frame.Hash(new Rectangle(c.X + 40, c.Y + 58, 24, 23)) == 403343690144035835UL &&
			scene.Frame.Hash(new Rectangle(c.X + 87, c.Y + 61, 30, 17)) == 275487845087813616UL;
	}

	internal static bool EmptyInscription(Scene scene)
	{
		// The 1.4 inscription diagram has three real slots. The other six
		// cells contain connecting lines, not items. Match the whole empty
		// diagram, including both inputs and the result, before switching.
		if (scene == null || !scene.Cube.HasValue) return false;
		Point c = scene.Cube.Value;
		return scene.Frame.Hash(new Rectangle(c.X + 98, c.Y + 136, 116, 116)) == 1939396234088520208UL;
	}

	internal static bool IsOpen(Scene scene)
	{
		if (scene == null || !scene.Cube.HasValue)
		{
			return false;
		}
		Point value = scene.Cube.Value;
		if (!Synthesis.Matches(scene.Frame, value.X + 92, value.Y + 86))
		{
			return Corrosion.Matches(scene.Frame, value.X + 47, value.Y + 139);
		}
		return true;
	}
}

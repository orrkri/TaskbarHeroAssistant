using System.Drawing;

internal static class CubeModeMenu
{
	private static readonly Template Synthesis = new Template("synthesis_menu");

	private static readonly Template Corrosion = new Template("corrosion_menu");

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

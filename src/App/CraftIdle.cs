using System.Drawing;
using System.Threading;

internal static class CraftIdle
{
	private static readonly Template Recipe = new Template("cube_idle_recipe");

	private static readonly Template Action = new Template("cube_idle_action");

	internal static bool TryRead(Recognition vision, Scene scene, CancellationToken token, out ulong fingerprint)
	{
		token.ThrowIfCancellationRequested();
		fingerprint = 0uL;
		if (scene == null || !scene.Cube.HasValue || ConnectionStatus.IsRetrying(scene.Frame, token))
		{
			return false;
		}
		Point value = scene.Cube.Value;
		if (!vision.Synthesis.Matches(scene.Frame, value.X + 72, value.Y + 59) || !vision.IsEquipment(scene.Frame, value) || !vision.Unchecked.Matches(scene.Frame, value.X + 47, value.Y + 322))
		{
			return false;
		}
		if (!Recipe.Matches(scene.Frame, value.X + 31, value.Y + 371) || !Action.Matches(scene.Frame, value.X + 185, value.Y + 278))
		{
			return false;
		}
		ulong num = 1469598103934665603uL;
		for (int i = 0; i < 9; i++)
		{
			token.ThrowIfCancellationRequested();
			Rectangle slot = Scene.Material(value, i);
			if (!Recognition.EmptyMaterial(scene.Frame, slot))
			{
				return false;
			}
			num = (num ^ scene.Frame.Hash(new Rectangle(slot.X + 6, slot.Y + 6, 24, 24))) * 1099511628211L;
		}
		fingerprint = ((num ^ (uint)value.X) * 1099511628211L) ^ (uint)value.Y;
		return true;
	}
}

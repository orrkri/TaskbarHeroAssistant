using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

internal static class VisionProbe
{
	[STAThread]
	private static void Main(string[] args)
	{
		GameVision.SetProcessDpiAwarenessContext(new IntPtr(-4));
		if (args.Length != 1)
		{
			throw new ArgumentException("需要输出截图路径。");
		}
		using (Bitmap bitmap = GameVision.Capture(GameVision.FindWindow()))
		{
			bitmap.Save(Path.GetFullPath(args[0]), ImageFormat.Png);
		}
	}
}

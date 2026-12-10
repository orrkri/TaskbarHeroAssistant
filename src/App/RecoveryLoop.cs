using System;
using System.Collections.Generic;
using System.Threading;

internal static class RecoveryLoop
{
	private static readonly HashSet<string> transientMessages = new HashSet<string>(StringComparer.Ordinal)
	{
		"游戏进程已变化，已停止。", "游戏窗口已经变化，未发送后台输入。", "无法定位游戏窗口。", "需要且只能有一个 TaskBarHero 游戏窗口。", "没有有效的 TaskbarHero 游戏窗口，未连接后台输入。", "未找到有效的游戏窗口，后台检测未执行。", "无法确认后台检测的游戏进程。", "游戏进程已结束，后台检测未执行。", "游戏窗口不可见。", "请保持游戏窗口非最小化。",
		"游戏窗口已最小化或尺寸无效，无法检测后台兼容性。", "请先展开英雄背包，再连接后台输入。", "未识别英雄背包。请展开英雄面板并保持当前游戏缩放。", "移开鼠标后仍未确认英雄面板与提示状态，已保存提示关闭失败画面。请检查英雄背包是否展开。", "点击前内容发生变化，已暂停。", "点击前复核未通过，已暂停。", "仓库连续两次未响应，未转移物品。请检查游戏是否被遮挡。", "魔方连续两次未关闭，未尝试入库。已保存最近暂停画面。", "魔方连续两次未打开，未执行合成。请检查游戏是否被遮挡。", "背包尚未确认到顶；小步滚动重试后仍无法校准，已保存背包定位失败画面。",
		"未确认滚动后的背包格子位置，已暂停；未操作该页物品。", "背包滚动未响应且未找到扩容标记，无法确认已扫描到底，已暂停。", "背包扫描超过120段仍未找到末尾，已暂停。", "入库界面变化，已暂停。", "材料在检查过程中发生变化，未合成。", "游戏配方品质未能与材料品质对应，未合成。", "高品质材料逐件文字核对失败，未合成。", "未能读清当前物品提示，将稍后重试。", "未能读清当前物品提示，未执行合成或入库。", "OCR 超时或失败。",
		"后台输入尚未连接。", "后台输入组件未就绪，未发送操作。", "后台输入心跳中断。", "后台输入仍在停用，心跳到期后会自动恢复游戏输入。", "后台输入租约初始化超时。", "后台输入组件连接超时，未启用后台；请查看组件诊断或重启游戏后重试。", "游戏画面未及时刷新，尚未确认滚轮输入已处理；已暂停。请恢复游戏画面后重试。", "上一次后台采集尚未返回；本次检测已取消。", "后台窗口采集超时；此窗口尚不能用于后台模式。", "游戏没有提供可用的后台窗口画面。",
		"游戏窗口尺寸在后台采集时发生变化，请重新检测。", "后台采集返回黑屏或空白画面，后台模式不可用。"
	};

	internal static void Run(Action work, Action<Exception, int, int> onRetry, Action<int> wait, CancellationToken token)
	{
		BoundedRecovery.Run(work, onRetry, wait, token, IsRecoverable);
	}

	internal static bool IsRecoverable(Exception error)
	{
		if (error == null)
		{
			return false;
		}
		for (Exception ex = error; ex != null; ex = ex.InnerException)
		{
			if (ex is OperationCanceledException || ex is ArgumentException || ex is NullReferenceException || ex is ObjectDisposedException)
			{
				return false;
			}
			string message = ex.Message;
			if (message.IndexOf("人工移动鼠标", StringComparison.Ordinal) >= 0 || message.IndexOf("位置被其他窗口遮挡", StringComparison.Ordinal) >= 0 || message.IndexOf("另一个助手", StringComparison.Ordinal) >= 0 || message.IndexOf("协议不匹配", StringComparison.Ordinal) >= 0 || message.IndexOf("共享区长度不匹配", StringComparison.Ordinal) >= 0 || message.IndexOf("共享区属于其他游戏进程", StringComparison.Ordinal) >= 0 || message.IndexOf("后端尚未受支持", StringComparison.Ordinal) >= 0)
			{
				return false;
			}
		}
		if (error is RetryableOperationException || error is TimeoutException)
		{
			return true;
		}
		if (error.GetType() == typeof(InvalidOperationException))
		{
			return transientMessages.Contains(error.Message);
		}
		return false;
	}
}

using System;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class AnalysisConnection
{
    internal static void Prompt(Control owner)
    {
        using (var dialog=new Form { Text="连接本机存档", StartPosition=FormStartPosition.CenterParent,
            ClientSize=new Size(430,174), FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false })
        using (var lifetime=new CancellationTokenSource())
        {
            var hint=new Label {Text="默认使用随包的只读分析器，无需口令。已有分析口令也可在此验证并保存到当前 Windows 用户。", AutoSize=false,Bounds=new Rectangle(16,12,398,48)};
            var entry=new TextBox {UseSystemPasswordChar=true,AccessibleName="已有存档分析口令（可选）", Bounds=new Rectangle(16,63,395,26),MaxLength=1024};
            var action=new Button {Text="检查连接",Bounds=new Rectangle(310,105,102,36)};
            var state=new Label {Bounds=new Rectangle(16,102,289,58)};
            dialog.Controls.AddRange(new Control[]{hint,entry,state,action});dialog.AcceptButton=action;
            dialog.FormClosing+=delegate {lifetime.Cancel();};
            entry.TextChanged+=delegate {action.Text=entry.TextLength>0?"验证并保存":"检查连接";};
            action.Click+=async delegate {
                action.Enabled=false;entry.Enabled=false;state.Text="正在读取本机存档…";
                try {
                    using(var clock=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
                    using(var source=new LocalAnalyticsSource(AppDomain.CurrentDomain.BaseDirectory))
                    {
                        clock.CancelAfter(10000);
                        if(entry.TextLength==0) await source.SnapshotAsync(clock.Token);
                        else await source.ValidateAndSaveAsync(entry.Text,clock.Token);
                    }
                    if(!dialog.IsDisposed) {entry.Clear();state.Text="已连接。分析页将在下次刷新时更新。";}
                } catch(Exception) {if(!dialog.IsDisposed) state.Text="未能读取当前存档。请确认游戏已保存，并检查分析组件或输入的口令。";}
                finally {if(!dialog.IsDisposed){action.Enabled=true;entry.Enabled=true;}}
            };
            dialog.ShowDialog(owner.FindForm());
        }
    }
}

internal sealed partial class LocalAnalyticsSource
{
    internal async Task ValidateAndSaveAsync(string password,CancellationToken token)
    {
        if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TBH_ES3_KEY")))
            throw new InvalidOperationException("An environment credential is already configured.");
        await ReadSnapshotWithPasswordAsync(password,token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        byte[] plain=Encoding.UTF8.GetBytes(password);
        string temp=null;
        try {
            byte[] protectedBytes=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(keyPath));
            temp=keyPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllBytes(temp,protectedBytes);
            if(File.Exists(keyPath)) File.Replace(temp,keyPath,null);
            else File.Move(temp,keyPath);
        } finally {Array.Clear(plain,0,plain.Length);if(temp!=null && File.Exists(temp)) File.Delete(temp);}
    }
}

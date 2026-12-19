using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QidongqiPortable
{
    internal static class OperationFlowTests
    {
        private static T Field<T>(object owner, string name)
        {
            return (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void Click(Button button)
        {
            typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(button, new object[] { EventArgs.Empty });
        }

        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            using (var owner = new Form { Opacity = 0, ShowInTaskbar = false })
            {
                owner.Show();
                using (var progress = new OperationProgressForm("下载", "下载完成，现在我们就开始游戏吧",
                    "现在开始", "暂时不了", delegate { }))
                using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
                {
                    progress.Opacity = 0;
                    bool completed = false;
                    timer.Tick += delegate
                    {
                        var primary = Field<Button>(progress, "primary");
                        if (!primary.Visible) return;
                        Check(progress.Modal, "进度弹窗不是模态窗口");
                        Check(Field<ProgressBar>(progress, "bar").Value == 100, "完成时进度条没有满格");
                        completed = true;
                        timer.Stop();
                        Click(primary);
                    };
                    timer.Start();
                    var choice = progress.Run(owner, async delegate
                    {
                        progress.Report("正在下载", 50);
                        await Task.Delay(60);
                    });
                    Check(completed && choice == DialogResult.Yes, "完成后的现在开始分支");
                    Check(owner.Enabled, "弹窗关闭后主界面没有恢复");
                }

                using (var token = new CancellationTokenSource())
                using (var progress = new OperationProgressForm("部署", "游戏已经准备就绪",
                    "启动游戏", "关闭", delegate { token.Cancel(); }))
                using (var timer = new System.Windows.Forms.Timer { Interval = 20 })
                {
                    progress.Opacity = 0;
                    bool requested = false;
                    timer.Tick += delegate
                    {
                        if (!requested)
                        {
                            requested = true;
                            Click(Field<Button>(progress, "cancel"));
                        }
                        else if (Field<Button>(progress, "secondary").Visible)
                        {
                            timer.Stop();
                            Click(Field<Button>(progress, "secondary"));
                        }
                    };
                    timer.Start();
                    var choice = progress.Run(owner, async delegate { await Task.Delay(500, token.Token); });
                    Check(token.IsCancellationRequested && choice == DialogResult.No, "取消分支");
                }
            }
            Console.WriteLine("Operation flow tests passed.");
        }
    }
}

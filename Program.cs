using System;
using System.Windows.Forms;

namespace MiniGameWindow
{
    internal static class Program
    {
        [STAThread]
        private static int Main()
        {
            try
            {
                GameWindow.Run(AppDomain.CurrentDomain.BaseDirectory);
                return 0;
            }
            catch (Exception error)
            {
                MessageBox.Show("小窗启动失败。请完整解压发布包后重试。\r\n\r\n" + error.Message,
                    "游戏小窗", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}

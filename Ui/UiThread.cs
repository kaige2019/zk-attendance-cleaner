using System;
using System.Windows.Forms;

namespace ZKAttendanceCleaner.Ui
{
    /// <summary>统一的 UI 线程回调，避免每个窗口各写一份 SafeInvoke。</summary>
    public static class UiThread
    {
        public static void Post(Control owner, Action action)
        {
            if (owner == null || action == null || owner.IsDisposed) return;
            if (!owner.InvokeRequired)
            {
                action();
                return;
            }
            try
            {
                owner.BeginInvoke((Action)(() =>
                {
                    if (!owner.IsDisposed) action();
                }));
            }
            catch
            {
                // 窗口正在关闭时 BeginInvoke 可能失败，不能因此影响后台任务。
            }
        }
    }
}

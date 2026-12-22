using System;
using System.Threading;

namespace FinTale.Desktop;

/// <summary>
/// 单实例互斥：所有实例共用同一个 user://inventory.json，同时运行会互相覆盖库存。
/// 用会话内命名 Mutex 保证同一用户会话只运行一个实例；不修改磁盘、不依赖 Godot，便于自动测试。
/// 注意：Mutex 所有权属于获取它的线程，需在同一线程（Godot 主线程）Dispose；进程异常退出时系统会自动释放。
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string DefaultName = "FinTale.SingleInstance";

    private Mutex? _mutex;

    /// <summary>当前实例是否拿到了锁；false 表示已有另一个实例在运行。</summary>
    public bool IsPrimary { get; }

    public SingleInstanceGuard(string name = DefaultName)
    {
        _mutex = new Mutex(initiallyOwned: false, name, out _);
        try
        {
            IsPrimary = _mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // 上一个实例异常退出未释放锁，但所有权已转给当前线程
            IsPrimary = true;
        }
    }

    public void Dispose()
    {
        if (_mutex == null)
            return;

        if (IsPrimary)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // 非持有线程或已释放：忽略，继续关闭句柄
            }
        }
        _mutex.Dispose();
        _mutex = null;
    }
}

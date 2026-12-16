using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using System.Diagnostics;
using FrameForge.Infrastructure;
using Microsoft.Win32.SafeHandles;

namespace FrameForge.Infrastructure.Tests;

public sealed class InstanceLeaseTests
{
    [Fact]
    public void UnlockBeforeCloseReleasesAStillDuplicatedDescription()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) return;
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"instance-lease-inherit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "instance.lock");
            File.WriteAllText(path, "");
            var raw = Open(path, 2);
            Assert.True(raw >= 0);
            var stream = new FileStream(new SafeFileHandle((IntPtr)raw, ownsHandle: true), FileAccess.ReadWrite);
            Assert.Equal(0, Flock(stream.SafeFileHandle, 2 | 4));
            var descriptor = Dup(stream.SafeFileHandle);
            Assert.True(descriptor >= 0);
            using var inherited = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
            var lease = new InstanceLease.UnixLease(stream);
            Assert.Throws<IOException>(() => InstanceLease.Open(path));
            lease.Dispose();
            using var next = InstanceLease.Open(path);
            lease.Dispose();
            Assert.Throws<IOException>(() => InstanceLease.Open(path));
        }
        finally { TestCleanup.DeleteDirectory(root); }
    }

    [Fact]
    public void ClosingWithoutUnlockLeavesTheDuplicatedDescriptionLocked()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) return;
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"instance-lease-inherit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "instance.lock");
            File.WriteAllText(path, "");
            var raw = Open(path, 2);
            Assert.True(raw >= 0);
            var stream = new FileStream(new SafeFileHandle((IntPtr)raw, ownsHandle: true), FileAccess.ReadWrite);
            Assert.Equal(0, Flock(stream.SafeFileHandle, 2 | 4));
            var descriptor = Dup(stream.SafeFileHandle);
            Assert.True(descriptor >= 0);
            using (var inherited = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true))
            {
                stream.Dispose();
                Assert.Throws<IOException>(() => InstanceLease.Open(path));
            }
            // Le descripteur brut ci-dessus n'est pas close-on-exec : un processus lancé par un autre test au même
            // instant peut le garder ouvert un court moment. Le verrou doit se libérer dès sa fermeture.
            IDisposable? next = null;
            for (var attempt = 0; attempt < 100 && next is null; attempt++)
            {
                try { next = InstanceLease.Open(path); }
                catch (IOException) when (attempt < 99) { Thread.Sleep(20); }
            }

            Assert.NotNull(next);
            next.Dispose();
        }
        finally { TestCleanup.DeleteDirectory(root); }
    }

    [Fact]
    public void InterruptedFlockIsRetriedButContentionAndOtherErrorsAreNot()
    {
        var calls = 0;
        var error = InstanceLease.RetryInterruptedFlock(() => ++calls < 3 ? (-1, 4) : (0, 0));
        Assert.Equal(0, error);
        Assert.Equal(3, calls);
        calls = 0;
        error = InstanceLease.RetryInterruptedFlock(() => { calls++; return (-1, 35); });
        Assert.Equal(35, error);
        Assert.Equal(1, calls);
        calls = 0;
        error = InstanceLease.RetryInterruptedFlock(() => { calls++; return (-1, 9); });
        Assert.Equal(9, error);
        Assert.Equal(1, calls);
        calls = 0;
        error = InstanceLease.RetryInterruptedFlock(() => { calls++; return (-1, 4); });
        Assert.Equal(4, error);
        Assert.Equal(16, calls);
    }

    [Fact]
    public void ReacquisitionRemainsReliableWhileOtherThreadsStartProcesses()
    {
        if ((!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) || !File.Exists("/usr/bin/true")) return;
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"instance-lease-process-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        using var stop = new ManualResetEventSlim();
        using var started = new CountdownEvent(2);
        var failures = new ConcurrentQueue<Exception>();
        var launches = 0;
        var workers = Enumerable.Range(0, 2).Select(_ => new Thread(() =>
        {
            started.Signal();
            try
            {
                while (!stop.IsSet)
                {
                    using var process = Process.Start(new ProcessStartInfo("/usr/bin/true") { UseShellExecute = false })
                        ?? throw new InvalidOperationException("Processus de test indisponible.");
                    process.WaitForExit();
                    if (process.ExitCode != 0) throw new InvalidOperationException("Processus de test échoué.");
                    Interlocked.Increment(ref launches);
                }
            }
            catch (Exception exception) { failures.Enqueue(exception); }
        })).ToArray();
        try
        {
            foreach (var worker in workers) worker.Start();
            Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
            var path = Path.Combine(root, "instance.lock");
            for (var iteration = 0; iteration < 2000; iteration++)
            {
                using var lease = InstanceLease.Open(path);
            }
        }
        finally
        {
            stop.Set();
            foreach (var worker in workers) worker.Join();
            TestCleanup.DeleteDirectory(root);
        }
        Assert.Empty(failures);
        Assert.True(launches > 0);
    }

    [DllImport("libc", EntryPoint = "flock", ExactSpelling = true)]
    private static extern int Flock(SafeFileHandle handle, int operation);

    [DllImport("libc", EntryPoint = "dup", ExactSpelling = true)]
    private static extern int Dup(SafeFileHandle handle);

    [DllImport("libc", EntryPoint = "open", ExactSpelling = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MicMute.Tests;

internal static class AudioCases
{
    public static void Run(Action<string, Action> test)
    {
        test(nameof(AudioWorkRunsSeriallyOnStaWithoutBlockingCaller), AudioWorkRunsSeriallyOnStaWithoutBlockingCaller);
        test(nameof(AudioWorkerDisposalDoesNotWaitForStalledDriverWork), AudioWorkerDisposalDoesNotWaitForStalledDriverWork);
        test(nameof(OldNotificationCannotReplaceNewerMuteState), OldNotificationCannotReplaceNewerMuteState);
        test(nameof(WindowsMicrophonesCanBeListedWithoutChangingThem), WindowsMicrophonesCanBeListedWithoutChangingThem);
    }

    /// <summary>The only test that uses real hardware. It reads names and states and changes nothing.</summary>
    private static void WindowsMicrophonesCanBeListedWithoutChangingThem()
    {
        using var controller = new AudioController();
        List<AudioDevice> choices = controller.GetDeviceChoicesAsync().GetAwaiter().GetResult();
        if (choices.Count == 0) return; // a PC or build server without a microphone
        Check.Equal(string.Empty, choices[0].Id, "the first entry follows the Windows default");
        Check.True(choices.Count > 1 && choices[1].Id.StartsWith("{0.0.1.", StringComparison.Ordinal), "real entries are capture endpoints");
        controller.SetTargetDevice(string.Empty);
        controller.Settle();
        Check.True(controller.CurrentDeviceId.Length > 0 && controller.CurrentDeviceName != "No Device", "the default microphone must be found");
        using var second = new AudioController();
        second.SetTargetDevice(string.Empty);
        second.Settle();
        Check.Equal(controller.IsMuted, second.IsMuted, "reading must not change the mute state");
    }

    private static void AudioWorkRunsSeriallyOnStaWithoutBlockingCaller()
    {
        using var worker = new AudioWorkQueue();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var order = new List<int>();
        Task<int> first = worker.InvokeAsync(() =>
        {
            order.Add(1);
            entered.Set();
            release.Wait();
            return 1;
        });
        Check.True(entered.Wait(TimeSpan.FromSeconds(2)), "audio work did not start");

        try
        {
            Task<Task<ApartmentState>> queued = Task.Factory.StartNew(() => worker.InvokeAsync(() =>
            {
                order.Add(2);
                return Thread.CurrentThread.GetApartmentState();
            }), CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);
            Check.True(queued.Wait(TimeSpan.FromSeconds(2)), "queueing audio work must not wait for the active COM operation");
            Check.True(!queued.Result.IsCompleted, "later audio work must wait its turn");
            release.Set();
            Check.Equal(1, first.GetAwaiter().GetResult());
            Check.Equal(ApartmentState.STA, queued.Result.GetAwaiter().GetResult());
            Check.Equal(2, order.Count);
            Check.Equal(1, order[0]);
            Check.Equal(2, order[1]);
        }
        finally { release.Set(); }
    }

    private static void OldNotificationCannotReplaceNewerMuteState()
    {
        var state = new AudioMuteState();
        state.RecordLocalChange(true);
        state.RecordLocalChange(false);
        int reads = 0;
        bool staleAccepted = state.TryApplyNotification(true, () => { reads++; return false; }, out _);
        Check.True(!staleAccepted, "an old muted notification must not replace the current live state");
        Check.Equal(1, reads);
        Check.Equal(false, state.Current);

        bool currentAccepted = state.TryApplyNotification(true, () => true, out bool reported);
        Check.True(currentAccepted, "a real external mute change must still be reported");
        Check.True(reported);
    }

    private static void AudioWorkerDisposalDoesNotWaitForStalledDriverWork()
    {
        var worker = new AudioWorkQueue();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task blocked = worker.InvokeAsync(() => { entered.Set(); release.Wait(); });
        Check.True(entered.Wait(TimeSpan.FromSeconds(2)), "audio work did not start");
        Task disposal = Task.Run(worker.Dispose);
        try
        {
            Check.True(disposal.Wait(TimeSpan.FromMilliseconds(500)),
                "closing the app must not wait several seconds for a stalled audio operation");
        }
        finally
        {
            release.Set();
            disposal.Wait(TimeSpan.FromSeconds(5));
            worker.Dispose();
        }
    }

}

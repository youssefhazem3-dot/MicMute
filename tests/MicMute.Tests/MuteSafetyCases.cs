using System;
using System.Collections.Generic;
using System.Linq;

namespace MicMute.Tests;

/// <summary>The microphone must never go live without the user knowing.</summary>
internal static class MuteSafetyCases
{
    public static void Run(Action<string, Action> test)
    {
        test("fix 1: Always Start Muted reaches a microphone that appears after launch", StartupMuteWaitsForMicrophone);
        test("fix 1: Always Start Live reaches a microphone that appears after launch", StartupLiveWaitsForMicrophone);
        test("fix 2: a muted user stays muted when a new microphone becomes the default", MuteFollowsNewDefault);
        test("fix 2: a muted user stays muted after unplugging and plugging in another microphone", MuteSurvivesUnplugging);
        test("fix 2: a muted user stays muted when choosing another microphone in the list", MuteFollowsChosenMicrophone);
        test("fix 2: a microphone that is already muted is never unmuted, and the user is told", NeverUnmutesANewMicrophone);
        test("fix 2: a microphone that refuses to mute is reported as live", RefusedMuteIsReported);
        test("fix 3: Hold returns to the earlier state on release", HoldRestores);
        test("fix 3: Hold ends muted even if another app muted meanwhile", HoldIgnoresExternalMute);
        test("fix 3: push-to-mute ends live even if another app unmuted meanwhile", HoldIgnoresExternalUnmute);
        test("fix 3: a deliberate toggle during Hold is kept", ToggleDuringHoldWins);
        test("fix 3: quitting during Hold does not leave the microphone open", QuitDuringHoldRestores);
        test("Mute Lock reverts other apps and follows to a new microphone", MuteLockHolds);
        test("Sync All Mics changes every microphone", SyncChangesAll);
        test("changes made by other apps are still shown", ExternalChangesAreReported);
        test("fix 12: the list starts with a Windows default entry", ListOffersWindowsDefault);
        test("toggling without a microphone warns and does nothing", ToggleWithoutMicrophone);
    }

    private sealed class Rig : IDisposable
    {
        public readonly FakeMicrophones Mics = new();
        public readonly AudioController Audio;
        public readonly List<(bool Muted, bool Osd)> Events = new();
        public readonly List<string> Warnings = new();

        public Rig()
        {
            Audio = new AudioController(() => Mics);
            Audio.MuteStateChanged += (_, e) => { lock (Events) Events.Add((e.IsMuted, e.ShowOsd)); };
            Audio.WarningNotification += (_, m) => { lock (Warnings) Warnings.Add(m); };
        }

        public Rig Start(string target = "") { Audio.SetTargetDevice(target); Audio.Settle(); Events.Clear(); return this; }
        public void Do(Action<AudioController> action) { action(Audio); Audio.Settle(); }
        public void Dispose() => Audio.Dispose();
    }

    private static void StartupMuteWaitsForMicrophone()
    {
        using var rig = new Rig();
        rig.Audio.SetTargetDevice("");
        rig.Do(a => a.SetMute(true, showOsd: false));
        Check.True(!rig.Audio.IsMuted, "nothing to mute yet");
        var late = rig.Mics.Plug("late");
        rig.Audio.Settle();
        Check.True(late.Muted, "the late microphone must be muted");
        Check.True(rig.Audio.IsMuted);
        Check.True(rig.Events.All(e => !e.Osd), "startup must stay silent");
    }

    private static void StartupLiveWaitsForMicrophone()
    {
        using var rig = new Rig();
        rig.Audio.SetTargetDevice("");
        rig.Do(a => a.SetMute(false, showOsd: false));
        var late = rig.Mics.Plug("late", muted: true);
        rig.Audio.Settle();
        Check.True(!late.Muted, "Always Start Live is an explicit request and must be honored");
    }

    private static void MuteFollowsNewDefault()
    {
        using var rig = new Rig();
        rig.Mics.Plug("desk");
        rig.Start().Do(a => a.ToggleMute());
        rig.Events.Clear();
        var headset = rig.Mics.Plug("headset");
        rig.Audio.Settle();
        Check.Equal("headset", rig.Audio.CurrentDeviceId);
        Check.True(headset.Muted && rig.Audio.IsMuted, "the new microphone must be muted too");
        Check.True(rig.Events.All(e => e.Muted && !e.Osd), "nothing changed for the user, so nothing is announced");
    }

    private static void MuteSurvivesUnplugging()
    {
        using var rig = new Rig();
        var first = rig.Mics.Plug("first");
        rig.Start().Do(a => a.ToggleMute());
        rig.Mics.Unplug(first);
        rig.Audio.Settle();
        Check.Equal("", rig.Audio.CurrentDeviceId);
        var second = rig.Mics.Plug("second");
        rig.Audio.Settle();
        Check.True(second.Muted, "mute must survive a moment without any microphone");
    }

    private static void MuteFollowsChosenMicrophone()
    {
        using var rig = new Rig();
        rig.Mics.Plug("a");
        var other = rig.Mics.Plug("b", makeDefault: false);
        rig.Start().Do(a => a.ToggleMute());
        rig.Do(a => a.SetTargetDevice("b"));
        Check.True(other.Muted && rig.Audio.CurrentDeviceId == "b");
    }

    private static void NeverUnmutesANewMicrophone()
    {
        using var rig = new Rig();
        rig.Mics.Plug("desk");
        rig.Start();
        var headset = rig.Mics.Plug("headset", muted: true);
        rig.Audio.Settle();
        Check.True(headset.Muted && rig.Audio.IsMuted, "a live user must not unmute someone's muted microphone");
        Check.True(rig.Events.Contains((true, true)), "the change from live to muted must be shown");
    }

    private static void RefusedMuteIsReported()
    {
        using var rig = new Rig();
        rig.Mics.Plug("desk");
        rig.Start().Do(a => a.ToggleMute());
        rig.Events.Clear();
        // Plug it in only after it refuses changes, as a broken driver would.
        var stubborn = rig.Mics.Plug("stubborn", makeDefault: false);
        stubborn.RejectsChanges = true;
        rig.Do(a => a.SetTargetDevice("stubborn"));
        Check.True(!rig.Audio.IsMuted, "the real state must be shown");
        Check.True(rig.Events.Contains((false, true)), "going live must be announced");
        Check.True(rig.Warnings.Any(w => w.Contains("Could not change the new microphone")), "and explained");
    }

    private static void HoldRestores()
    {
        using var rig = new Rig();
        var mic = rig.Mics.Plug("m", muted: true);
        rig.Start().Do(a => a.BeginHold());
        Check.True(!mic.Muted, "push-to-talk opens the microphone");
        rig.Do(a => a.EndHold());
        Check.True(mic.Muted, "and closes it again");
        rig.Do(a => a.EndHold());
        Check.True(mic.Muted, "an extra release changes nothing");
    }

    private static void HoldIgnoresExternalMute()
    {
        using var rig = new Rig();
        var mic = rig.Mics.Plug("m", muted: true);
        rig.Start().Do(a => a.BeginHold());
        mic.Muted = true; // Discord, a game, a headset button...
        rig.Audio.Settle();
        rig.Do(a => a.EndHold());
        Check.True(mic.Muted && rig.Audio.IsMuted, "the old code toggled here and left the microphone live");
    }

    private static void HoldIgnoresExternalUnmute()
    {
        using var rig = new Rig();
        var mic = rig.Mics.Plug("m");
        rig.Start().Do(a => a.BeginHold());
        Check.True(mic.Muted, "push-to-mute");
        mic.Muted = false;
        rig.Audio.Settle();
        rig.Do(a => a.EndHold());
        Check.True(!mic.Muted, "must end live, as before the press");
    }

    private static void ToggleDuringHoldWins()
    {
        using var rig = new Rig();
        var mic = rig.Mics.Plug("m", muted: true);
        rig.Start().Do(a => a.BeginHold());
        rig.Do(a => a.ToggleMute());
        Check.True(mic.Muted);
        rig.Do(a => a.ToggleMute());
        rig.Do(a => a.EndHold());
        Check.True(!mic.Muted, "the user's own click must survive the key release");
    }

    private static void QuitDuringHoldRestores()
    {
        var rig = new Rig();
        var mic = rig.Mics.Plug("m", muted: true);
        rig.Start().Do(a => a.BeginHold());
        Check.True(!mic.Muted);
        rig.Dispose();
        Check.True(mic.Muted, "push-to-talk must not stay open after quitting");
    }

    private static void MuteLockHolds()
    {
        using var rig = new Rig();
        var mic = rig.Mics.Plug("m");
        rig.Start().Do(a => a.LockMuteState = true);
        mic.Muted = true;
        rig.Audio.Settle();
        Check.True(!mic.Muted, "another app's change must be reverted");
        rig.Do(a => a.ToggleMute());
        Check.True(mic.Muted, "MicMute itself may still change it");
        var next = rig.Mics.Plug("next");
        rig.Audio.Settle();
        Check.True(next.Muted, "the lock follows to the new microphone");
    }

    private static void SyncChangesAll()
    {
        using var rig = new Rig();
        var a1 = rig.Mics.Plug("a");
        var b1 = rig.Mics.Plug("b");
        rig.Audio.SyncAllMicrophones = true;
        rig.Start().Do(a => a.ToggleMute());
        Check.True(a1.Muted && b1.Muted);
        rig.Do(a => a.ToggleMute());
        Check.True(!a1.Muted && !b1.Muted);
    }

    private static void ExternalChangesAreReported()
    {
        using var rig = new Rig();
        var mic = rig.Mics.Plug("m");
        rig.Start();
        mic.Muted = true;
        rig.Audio.Settle();
        Check.True(rig.Audio.IsMuted && rig.Events.Contains((true, true)));
    }

    private static void ListOffersWindowsDefault()
    {
        using var rig = new Rig();
        Check.Equal(0, rig.Audio.GetDeviceChoicesAsync().GetAwaiter().GetResult().Count, "nothing to choose without a microphone");
        rig.Mics.Plug("a");
        rig.Mics.Plug("b");
        var choices = rig.Audio.GetDeviceChoicesAsync().GetAwaiter().GetResult();
        Check.Equal(3, choices.Count);
        Check.Equal("", choices[0].Id);
        Check.Equal("Windows default (Mic b)", choices[0].Name);
        rig.Start("a");
        Check.Equal("a", rig.Audio.CurrentDeviceId);
        rig.Do(a => a.SetTargetDevice(choices[0].Id));
        Check.Equal("b", rig.Audio.CurrentDeviceId, "choosing it must return to the Windows default");
    }

    private static void ToggleWithoutMicrophone()
    {
        using var rig = new Rig();
        rig.Do(a => a.ToggleMute());
        rig.Do(a => a.BeginHold());
        rig.Do(a => a.EndHold());
        Check.True(rig.Warnings.Count > 0);
        Check.True(!rig.Audio.IsMuted);
    }
}

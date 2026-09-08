using System.Reflection;
using System.Reflection.Emit;
using AutoActions.Displays;
using AudioSwitcher.AudioApi.CoreAudio;

namespace AutoActions.RegressionTests;

internal static class DeviceTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("Device.Display.EqualsNullIsFalse", EqualsNullIsFalse);
        yield return ("Device.Display.EqualValuesHaveEqualHashes", EqualValuesHaveEqualHashes);
        yield return ("Device.Audio.NativeRoleIsNotFlags", NativeRoleIsNotFlags);
        yield return ("Device.Audio.DefaultEndpointSetsBothRoles", DefaultEndpointSetsBothRoles);
        yield return ("Device.Display.EnumDisplayDevicesFailureReported", () => NativeFailure("EnumDisplayDevices", 0));
        yield return ("Device.Display.EnumDisplaySettingsFailureReported", () => NativeFailure("EnumDisplaySettings", 0));
        yield return ("Device.Display.BadModeReported", () => NativeFailure("ChangeDisplaySettingsEx", -2));
        yield return ("Device.Display.RestartRequiredReported", () => NativeFailure("ChangeDisplaySettingsEx", 1));
        yield return ("Device.Display.SuccessfulModeReturnsNormally", NativeSuccess);
        yield return ("Device.Display.MissingTargetCannotSave", DeviceActionTests.MissingDisplayCannotSave);
        yield return ("Device.Display.MissingTargetRunFailsExplicitly", DeviceActionTests.MissingDisplayRunFailsExplicitly);
        yield return ("Device.Audio.MissingRecordingTargetCannotSave", () => DeviceActionTests.PartiallyMissingAudioCannotSave(true));
        yield return ("Device.Audio.MissingPlaybackTargetCannotSave", () => DeviceActionTests.PartiallyMissingAudioCannotSave(false));
        yield return ("Device.Audio.MissingPlaybackRunFailsExplicitly", () => DeviceActionTests.MissingAudioRunFailsExplicitly(true));
        yield return ("Device.Audio.MissingRecordingRunFailsExplicitly", () => DeviceActionTests.MissingAudioRunFailsExplicitly(false));
    }

    private static void EqualsNullIsFalse()
    {
        var display = new Display("test", 17, 2);
        Check.False(display.Equals(null), "A display must compare unequal to null without throwing.");
    }

    private static void EqualValuesHaveEqualHashes()
    {
        var left = new Display("test", 17, 2);
        var right = new Display("test", 17, 2);
        Check.True(left.Equals(right), "Separate displays with equal values should compare equal.");
        Check.True(right.Equals(left), "Display equality must be symmetric.");
        Check.Equal(left.GetHashCode(), right.GetHashCode(), "Equal displays must have equal hash codes.");
        Check.Equal(1, new HashSet<Display> { left, right }.Count);
        Check.False(left.Equals(new Display("test", 18, 2)), "Different display identities must not compare equal.");
        Check.False(left.Equals(new object()));
    }

    private static void NativeRoleIsNotFlags()
    {
        Type role = typeof(CoreAudioController).Assembly.GetType("AudioSwitcher.AudioApi.CoreAudio.ERole", true)!;
        Check.False(role.IsDefined(typeof(FlagsAttribute), false), "Native ERole values are individual roles, not a flags mask.");
    }

    private static void DefaultEndpointSetsBothRoles()
    {
        MethodInfo method = typeof(CoreAudioController).GetMethod("SetDefaultDevice", new[] { typeof(CoreAudioDevice) })!;
        var instructions = DeviceIl.Read(method);
        var roles = new List<int>();
        for (int i = 0; i < instructions.Count; i++)
        {
            if (instructions[i].Operand is not MethodBase target ||
                target.DeclaringType?.FullName != "AudioSwitcher.AudioApi.CoreAudio.PolicyConfig" ||
                target.Name != "SetDefaultEndpoint") continue;
            int previous = i - 1;
            while (previous >= 0 && instructions[previous].Code == OpCodes.Nop) previous--;
            Check.True(previous >= 0 && DeviceIl.TryInteger(instructions[previous], out _),
                "SetDefaultEndpoint must receive an explicit native role.");
            DeviceIl.TryInteger(instructions[previous], out int role);
            roles.Add(role);
        }
        Check.True(roles.SequenceEqual(new[] { 0, 1 }),
            $"Expected separate Console(0) and Multimedia(1) API calls; observed [{string.Join(", ", roles)}].");
    }

    private static void NativeSuccess()
    {
        MethodInfo method = typeof(DisplayManagerBase).GetMethod("ChangeDisplaySetting", BindingFlags.Instance | BindingFlags.NonPublic)!;
        DeviceIl.AssertSuccessReturns(method, "ChangeDisplaySettingsEx", 0);
    }

    private static void NativeFailure(string api, int result)
    {
        MethodInfo method = typeof(DisplayManagerBase).GetMethod("ChangeDisplaySetting", BindingFlags.Instance | BindingFlags.NonPublic)!;
        DeviceIl.AssertFailureThrows(method, api, result);
    }
}

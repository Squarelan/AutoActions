using System.Globalization;
using System.Windows;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using AutoActions.Profiles.Actions;
using CodectoryCore.UI.Wpf;

namespace AutoActions.RegressionTests;

internal static class ActionEditorTests
{
    public static IEnumerable<(string Name, Action Body)> Cases()
    {
        yield return ("ActionEditor.resolution_updates_save_state_without_losing_focus", () => ResolutionUpdates(false));
        yield return ("ActionEditor.edit_existing_action_updates_save_state_without_losing_focus", () => ResolutionUpdates(true));
        yield return ("ActionEditor.accepts_pasted_multiplication_sign", () =>
        {
            var converter = new SizeTextConverter();
            Check.Equal(new System.Drawing.Size(3840, 2160),
                (System.Drawing.Size)converter.ConvertBack("3840 × 2160", typeof(System.Drawing.Size), null!, CultureInfo.InvariantCulture));
        });
        yield return ("ActionEditor.preserves_partial_resolution_input", PartialResolution);
        yield return ("ActionEditor.clearing_resolution_invalidates_immediately", ClearResolution);
        yield return ("ActionEditor.refresh_rate_updates_and_invalidates_immediately", RefreshRate);
        yield return ("ActionEditor.rejects_zero_or_negative_dimensions", () =>
        {
            using var devices = new DeviceEnvironment();
            var action = new DisplayAction { ChangeResolution = true };
            foreach (var size in new[] { new System.Drawing.Size(0, 1080), new System.Drawing.Size(1920, 0), new System.Drawing.Size(-1, 1080) })
            {
                action.Resolution = size;
                Check.False(action.CanSave, "Both dimensions must be positive.");
            }
        });
        yield return ("ActionEditor.invalid_drafts_do_not_replace_persisted_values", () =>
        {
            using var devices = new DeviceEnvironment();
            var action = new DisplayAction
            {
                ChangeResolution = true, Resolution = new System.Drawing.Size(1920, 1080),
                ChangeRefreshRate = true, RefreshRate = 144
            };
            action.ResolutionText = "1920x";
            action.RefreshRateText = "invalid";
            Check.False(action.CanSave);
            var json = JObject.Parse(JsonConvert.SerializeObject(action));
            Check.True(json[nameof(action.ResolutionText)] == null);
            Check.True(json[nameof(action.RefreshRateText)] == null);
            var restored = json.ToObject<DisplayAction>()!;
            Check.Equal(new System.Drawing.Size(1920, 1080), restored.Resolution);
            Check.Equal(144, restored.RefreshRate);
            Check.True(restored.CanSave);
        });
        yield return ("ActionEditor.programmatic_values_refresh_editor_text", () =>
        {
            using var surface = new ActionEditorSurface();
            surface.Action.ChangeResolution = true;
            surface.Type(surface.ResolutionBox, "unfinished");
            surface.Action.Resolution = new System.Drawing.Size(3840, 2160);
            surface.Action.RefreshRate = 165;
            surface.Refresh();
            Check.Equal("3840x2160", surface.ResolutionBox.Text);
            Check.Equal("165", surface.RefreshRateBox.Text);
            Check.True(surface.SaveButton.IsEnabled);
        });
        yield return ("ActionEditor.draft_and_validation_notifications_do_not_write_settings", () =>
        {
            using var devices = new DeviceEnvironment();
            var action = new DisplayAction();
            foreach (string name in new[] { nameof(action.ResolutionText), nameof(action.RefreshRateText),
                nameof(action.CanSave), nameof(action.CannotSaveMessage), nameof(action.ActionDescription) })
                Check.False(AutoActionsDaemon.ShouldSaveSettingsChange(action, name), "UI-only notifications must not synchronously write settings.");
            Check.True(AutoActionsDaemon.ShouldSaveSettingsChange(action, nameof(action.Resolution)));
            Check.True(AutoActionsDaemon.ShouldSaveSettingsChange(action, nameof(action.RefreshRate)));
            Check.True(AutoActionsDaemon.ShouldSaveSettingsChange(action, nameof(action.ChangeResolution)));
            Check.True(AutoActionsDaemon.ShouldSaveSettingsChange(new UserAppSettings(), nameof(UserAppSettings.Language)));
        });
        yield return ("ActionEditor.validation_properties_notify_after_input_changes", () =>
        {
            using var devices = new DeviceEnvironment();
            var action = new DisplayAction { ChangeResolution = true };
            var changed = new HashSet<string?>();
            action.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            action.Resolution = new System.Drawing.Size(2560, 1440);
            Check.True(changed.Contains(nameof(action.CanSave)), "CanSave must notify its bindings.");
            Check.True(changed.Contains(nameof(action.CannotSaveMessage)), "Validation text must notify its bindings.");
        });
    }

    private static void ResolutionUpdates(bool editing)
    {
        using var surface = new ActionEditorSurface(editing);
        surface.Action.ChangeResolution = true;
        surface.Refresh();
        Check.False(surface.SaveButton.IsEnabled);
        surface.Capture(editing ? "edit-invalid" : "add-invalid");
        surface.Type(surface.ResolutionBox, "2560x1440");
        surface.Capture(editing ? "edit-valid" : "add-valid");
        Check.Equal(new System.Drawing.Size(2560, 1440), surface.Action.Resolution);
        Check.True(surface.Adder.CanCreate);
        Check.True(surface.SaveButton.IsEnabled, "The button must update before focus leaves the input.");
        Check.Equal(Visibility.Collapsed, surface.ErrorText.Visibility);
    }

    private static void PartialResolution()
    {
        using var surface = new ActionEditorSurface();
        surface.Action.ChangeResolution = true;
        foreach (string text in new[] { "1", "19", "192", "1920", "1920x", "1920x1", "1920x10", "1920x108", "1920x1080" })
        {
            surface.Type(surface.ResolutionBox, text);
            Check.Equal(text, surface.ResolutionBox.Text, "Validation must not replace text while the user types.");
        }
        Check.Equal(new System.Drawing.Size(1920, 1080), surface.Action.Resolution);
        Check.True(surface.SaveButton.IsEnabled);
    }

    private static void ClearResolution()
    {
        using var surface = new ActionEditorSurface();
        surface.Action.ChangeResolution = true;
        surface.Type(surface.ResolutionBox, "1920x1080");
        Check.True(surface.SaveButton.IsEnabled);
        surface.Type(surface.ResolutionBox, "");
        Check.False(surface.SaveButton.IsEnabled, "An empty field must not keep the last valid save state.");
        Check.Equal("", surface.ResolutionBox.Text);
        Check.Equal(Visibility.Visible, surface.ErrorText.Visibility);
        surface.Action.ChangeResolution = false;
        surface.Refresh();
        Check.True(surface.SaveButton.IsEnabled, "A disabled setting must not block the form.");
    }

    private static void RefreshRate()
    {
        using var surface = new ActionEditorSurface();
        surface.Action.ChangeRefreshRate = true;
        surface.Type(surface.RefreshRateBox, "144");
        Check.Equal(144, surface.Action.RefreshRate);
        Check.True(surface.SaveButton.IsEnabled);
        foreach (string text in new[] { "", "-1", "0", "invalid" })
        {
            surface.Type(surface.RefreshRateBox, text);
            Check.False(surface.SaveButton.IsEnabled, "Invalid refresh rate must invalidate the whole form immediately.");
            Check.Equal(text, surface.RefreshRateBox.Text);
        }
        surface.Type(surface.RefreshRateBox, "165");
        Check.True(surface.SaveButton.IsEnabled);
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using AutoActions.Profiles.Actions;
using AutoActions.Views;

namespace AutoActions.RegressionTests;

internal sealed class ActionEditorSurface : IDisposable
{
    public FluentTestSurface Harness { get; }
    public ProfileActionAdder Adder { get; }
    public DisplayAction Action => (DisplayAction)Adder.ProfileAction;
    public ProfileActionAdderView View { get; }
    public ComboBox ActionTypeSelector => (ComboBox)View.FindName("ActionType");
    public TextBox ResolutionBox => FluentTestSurface.Descendants<TextBox>(View).Single(box =>
        BindingOperations.GetBinding(box, TextBox.TextProperty)?.Path?.Path.StartsWith("Resolution", StringComparison.Ordinal) == true);
    public TextBox RefreshRateBox => FluentTestSurface.Descendants<TextBox>(View).Single(box =>
        BindingOperations.GetBinding(box, TextBox.TextProperty)?.Path?.Path.StartsWith("RefreshRate", StringComparison.Ordinal) == true);
    public Button SaveButton => FluentTestSurface.Descendants<Button>(View).Single(button =>
        BindingOperations.GetBinding(button, UIElement.IsEnabledProperty)?.Path?.Path == "CanCreate");
    public Button CancelButton => FluentTestSurface.Descendants<Button>(View).Single(button => button.IsCancel);
    public TextBlock ErrorText => FluentTestSurface.Descendants<TextBlock>(View).Single(block =>
        BindingOperations.GetBinding(block, TextBlock.TextProperty)?.Path?.Path == "ContentControlViewModel.CannotSaveMessage");

    public ActionEditorSurface(bool editing = false, bool dark = false, int width = 620, int height = 610, double scale = 1, bool windowChrome = false)
    {
        Harness = new FluentTestSurface(dark, width, height, scale);
        Adder = editing ? new ProfileActionAdder(new DisplayAction()) : new ProfileActionAdder();
        View = new ProfileActionAdderView { DataContext = Adder };
        if (windowChrome)
        {
            var host = new Window
            {
                Content = View, DataContext = Adder,
                Style = FluentTestSurface.Resource<Style>("FluentWindowStyle"),
                MinWidth = Math.Min(width, 500), MinHeight = Math.Min(height, 400)
            };
            host.SetBinding(Window.TitleProperty, new Binding(nameof(Adder.Title)));
            Harness.MountWindow(host);
        }
        else Harness.Mount(View);
        if (!editing) SelectAction(typeof(DisplayAction));
    }

    public void SelectAction(Type actionType)
    {
        ActionTypeSelector.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
            ActionTypeSelector.Items.Cast<ActionTypeDescription>().Single(item => item.ActionType == actionType));
        Refresh();
    }

    public void Type(TextBox box, string text)
    {
        Refresh();
        box.BringIntoView();
        Keyboard.Focus(box);
        Check.True(box.IsKeyboardFocusWithin, "Typing must keep real keyboard focus in the edited field.");
        box.SetCurrentValue(TextBox.TextProperty, text);
        Refresh();
        Check.True(box.IsKeyboardFocusWithin, "Validation must not steal keyboard focus.");
    }

    public void Refresh() => Harness.Refresh();
    public void Capture(string name) => Harness.Capture(name);

    public void Dispose()
    {
        View.DataContext = null;
        Harness.Dispose();
    }
}

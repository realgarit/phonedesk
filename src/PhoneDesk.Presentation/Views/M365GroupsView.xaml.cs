using Avalonia.Controls;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using PhoneDesk.Helpers;
using PhoneDesk.ViewModels;

namespace PhoneDesk.Views
{
    public partial class M365GroupsView : UserControl
    {
        public M365GroupsView()
        {
            InitializeComponent();
        }

        private M365GroupsViewModel? VM => DataContext as M365GroupsViewModel;

        // Confirm dialog intentionally does not close on backdrop click - it has action buttons only
        private void ConfirmVariablesBackdrop_PointerPressed(object? sender, PointerPressedEventArgs e) { }

        private void CreateGroupBackdrop_PointerPressed(object? sender, PointerPressedEventArgs e)
            => DialogEventHelper.CloseOnBackdropClick(VM, VM?.CloseCreateGroupDialogCommand);

        private void MembersBackdrop_PointerPressed(object? sender, PointerPressedEventArgs e)
            => DialogEventHelper.CloseOnBackdropClick(VM, VM?.CloseMembersCommand);

        private void MembersCard_PointerPressed(object? sender, PointerPressedEventArgs e) => DialogEventHelper.StopPropagation(sender, e);

        private void ConfirmVariablesCard_PointerPressed(object? sender, PointerPressedEventArgs e) => DialogEventHelper.StopPropagation(sender, e);
        private void CreateGroupCard_PointerPressed(object? sender, PointerPressedEventArgs e) => DialogEventHelper.StopPropagation(sender, e);
    }
}

using GameBarToDo.Models;
using GameBarToDo.ViewModels;
using Microsoft.Gaming.XboxGameBar;
using System;
using System.Collections.Generic;
using Windows.ApplicationModel;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace GameBarToDo.Views
{
    public sealed partial class NoteView : Page
    {
        public NoteViewModel ViewModel { get; } = new NoteViewModel();
        private XboxGameBarWidget widget = null;

        public NoteView()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            if (e.Parameter != null)
            {
                List<object> lists = (List<object>)e.Parameter;
                ViewModel.LoadNote(Convert.ToInt32(lists[1]), (string)lists[0], (string)lists[2]);
                ViewModel.SelectedList = (ListModel)lists[3];
                widget = (XboxGameBarWidget)lists[4];
                ViewModel.Widget = widget;
            }

            if (widget != null)
            {
                widget.SettingsClicked += Widget_SettingsClicked;
                widget.RequestedOpacityChanged += Widget_RequestedOpacityChanged;
                widget.GameBarDisplayModeChanged += Widget_GameBarDisplayModeChanged;

                Widget_RequestedOpacityChanged(widget, null);
                Widget_GameBarDisplayModeChanged(widget, null);
            }

            Application.Current.Suspending += SaveOnSuspending;
            Window.Current.Closed += SaveOnWindowClosed;
            base.OnNavigatedTo(e);
        }

        protected override async void OnNavigatedFrom(NavigationEventArgs e)
        {
            Application.Current.Suspending -= SaveOnSuspending;
            Window.Current.Closed -= SaveOnWindowClosed;
            if (widget != null)
            {
                widget.SettingsClicked -= Widget_SettingsClicked;
                widget.RequestedOpacityChanged -= Widget_RequestedOpacityChanged;
                widget.GameBarDisplayModeChanged -= Widget_GameBarDisplayModeChanged;
            }
            base.OnNavigatedFrom(e);
            await ViewModel.SavePendingNoteAsync();
        }

        private async void SaveOnSuspending(object sender, SuspendingEventArgs e)
        {
            var deferral = e.SuspendingOperation.GetDeferral();
            if (Dispatcher.HasThreadAccess)
            {
                await SaveBeforeSuspensionAsync(deferral);
            }
            else
            {
                bool dispatched = await Dispatcher.TryRunAsync(CoreDispatcherPriority.Normal,
                    async () => await SaveBeforeSuspensionAsync(deferral));
                if (!dispatched)
                {
                    deferral.Complete();
                }
            }
        }

        private async System.Threading.Tasks.Task SaveBeforeSuspensionAsync(SuspendingDeferral deferral)
        {
            try
            {
                await ViewModel.SavePendingNoteAsync();
            }
            finally
            {
                deferral.Complete();
            }
        }

        private async void SaveOnWindowClosed(object sender, CoreWindowEventArgs e)
        {
            Window.Current.Closed -= SaveOnWindowClosed;
            Application.Current.Suspending -= SaveOnSuspending;
            await ViewModel.SavePendingNoteAsync();
        }

        private async void Widget_GameBarDisplayModeChanged(XboxGameBarWidget sender, object args)
        {
            //Need to adjust Disabled visual stype
            await NoteTextBox.Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
            {
                if (sender.GameBarDisplayMode == XboxGameBarDisplayMode.PinnedOnly && sender.Pinned)
                {
                    NoteTextBox.IsEnabled = false;
                    HeaderTextBox.IsEnabled = false;
                }
                else
                {
                    NoteTextBox.IsEnabled = true;
                    HeaderTextBox.IsEnabled = true;
                }
            });
        }

        private async void Widget_RequestedOpacityChanged(XboxGameBarWidget sender, object args)
        {
            await BackgroundGrid.Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
            {
                // adjust the opacity of your background as appropriate
                BackgroundGrid.Opacity = sender.RequestedOpacity;
            });
        }

        private async void Widget_SettingsClicked(XboxGameBarWidget sender, object args)
        {
            await sender.ActivateSettingsAsync();
        }
    }
}

using GameBarToDo.ViewModels;
using Microsoft.Gaming.XboxGameBar;
using GameBarToDo.Models;
using System;
using System.Collections.Generic;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace GameBarToDo.Views
{
    public sealed partial class TasksView : Page
    {
        public TasksViewModel ViewModel { get; } = new TasksViewModel();
        private XboxGameBarWidget widget = null;

        public TasksView()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            if (e.Parameter != null)
            {
                List<object> lists = (List<object>)e.Parameter;
                ViewModel.SelectedList = (Models.ListModel)lists[0];
                widget = (XboxGameBarWidget)lists[1];
                ViewModel.Widget = widget;
            }

            //Hook up events for when the ui is updated.
            if (widget != null)
            {
                widget.SettingsClicked += Widget_SettingsClicked;
                widget.RequestedOpacityChanged += Widget_RequestedOpacityChanged;
                widget.GameBarDisplayModeChanged += Widget_GameBarDisplayModeChanged;

                Widget_RequestedOpacityChanged(widget, null);
                Widget_GameBarDisplayModeChanged(widget, null);
            }

            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            if (widget != null)
            {
                widget.SettingsClicked -= Widget_SettingsClicked;
                widget.RequestedOpacityChanged -= Widget_RequestedOpacityChanged;
                widget.GameBarDisplayModeChanged -= Widget_GameBarDisplayModeChanged;
            }
            base.OnNavigatedFrom(e);
        }

        private async void Widget_GameBarDisplayModeChanged(XboxGameBarWidget sender, object args)
        {
            await NewTaskGrid.Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
            {
                //If the widget is pinned and the overlay isn't on, hide the New Task grid.
                if (sender.GameBarDisplayMode == XboxGameBarDisplayMode.PinnedOnly && sender.Pinned)
                {
                    NewTaskGrid.Height = 0;
                    HeaderTextBox.IsEnabled = false;
                }
                else
                {
                    NewTaskGrid.Height = 40;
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

        private void TextBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                ViewModel.NewTaskCommand.Execute(ViewModel.NewTaskName);
            }
        }

        private async void DeleteTask_Click(object sender, RoutedEventArgs e)
        {
            if (((MenuFlyoutItem)sender).Tag is TaskModel task)
            {
                await ViewModel.DeleteTaskAsync(task);
            }
        }

        private async void TaskCheckBox_Click(object sender, RoutedEventArgs e)
        {
            var checkBox = (CheckBox)sender;
            if (checkBox.Tag is TaskModel task)
            {
                await ViewModel.UpdateTaskAsync(task, checkBox.IsChecked == true);
                if (ReferenceEquals(checkBox.Tag, task))
                {
                    checkBox.IsChecked = task.is_complete;
                }
            }
        }

        private void TextBlock_Loaded(object sender, RoutedEventArgs e)
        {
            var label = (TextBlock)sender;
            var checkBox = (CheckBox)((Grid)label.Parent).Children[0];
            SetTaskTextColor(label, checkBox.IsChecked == true);
        }

        private void TaskCheckStateChanged(object sender, RoutedEventArgs e)
        {
            var checkBox = (CheckBox)sender;
            if (checkBox.Parent is Grid row && row.Children.Count > 1 && row.Children[1] is TextBlock label)
            {
                SetTaskTextColor(label, checkBox.IsChecked == true);
            }
        }

        private void SetTaskTextColor(TextBlock label, bool isComplete)
        {
            if (isComplete)
            {
                label.Foreground = (Windows.UI.Xaml.Media.Brush)Resources["ButtonDisabledForegroundThemeBrush"];
            }
            else
            {
                label.ClearValue(TextBlock.ForegroundProperty);
            }
        }
    }
}

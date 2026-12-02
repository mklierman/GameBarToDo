using GameBarToDo.Helpers;
using GameBarToDo.Models;
using GameBarToDo.Views;
using Microsoft.Gaming.XboxGameBar;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using System.Threading.Tasks;

namespace GameBarToDo.ViewModels
{
    public class TasksViewModel : Observable
    {
        private string _listHeader;
        private string _newTaskName;
        private ListModel _selectedList;
        private TaskModel _selectedTask;
        private ObservableCollection<TaskModel> _tasks;
        private XboxGameBarWidget _widget;
        private readonly SQLiteHelper db;
        private readonly Frame rootFrame;

        public TasksViewModel() : this(new SQLiteHelper(), Window.Current.Content as Frame)
        {
        }

        internal TasksViewModel(SQLiteHelper db, Frame rootFrame)
        {
            this.db = db;
            this.rootFrame = rootFrame;
            //Initialize the Relay Commands
            BackCommand = new RelayCommand(GoBack);
            NewTaskCommand = new RelayCommand<string>(AddNewTask);
        }

        public RelayCommand BackCommand { get; private set; }
        public RelayCommand<string> NewTaskCommand { get; set; }

        /// <summary>
        /// The header displayed at the top of the ListItemsView page
        /// </summary>
        public string ListHeader
        {
            get => _listHeader;
            set
            {
                if (SelectedList != null && _listHeader != value)
                {
                    if (db.RenameList(value, SelectedList.id))
                    {
                        SelectedList.list_name = value;
                        Set(ref _listHeader, value);
                    }
                    else
                    {
                        OnPropertyChanged(nameof(ListHeader));
                        ShowRenameListError(value);
                    }
                }
            }
        }

        private async void ShowRenameListError(string value)
        {
            ContentDialog listAlreadyExistsDialog = new ContentDialog
            {
                Content = string.IsNullOrWhiteSpace(value) ? "Enter a list name." : "The list could not be renamed. Check that the name is available.",
                CloseButtonText = "Ok"
            };
            await listAlreadyExistsDialog.ShowAsync();
        }

        /// <summary>
        /// The name for a new Task
        /// </summary>
        public string NewTaskName
        {
            get => _newTaskName;
            set => Set(ref _newTaskName, value);
        }

        /// <summary>
        /// The ListModel object for the currently listed tasks
        /// </summary>
        public ListModel SelectedList
        {
            get => _selectedList;
            set
            {
                Set(ref _selectedList, value);
                if (value != null)
                {
                    GetTasks();
                    Set(ref _listHeader, value.list_name, nameof(ListHeader));
                }
            }
        }

        /// <summary>
        /// The Task object that a user clicks on
        /// </summary>
        public TaskModel SelectedTask
        {
            get => _selectedTask;
            set
            {
                Set(ref _selectedTask, value);
                if (value != null)
                {
                    //Check if Task has note
                    NoteModel note = db.GetNote(SelectedTask);

                    //If it doesn't have a note, create a blank one
                    if (note == null)
                    {
                        note = db.AddNewNoteToTable("", SelectedTask.id);
                    }
                    if (note == null)
                    {
                        GetTasks();
                        return;
                    }

                    //Navigate to Note page
                    List<object> list = new List<object>
                    {
                        note.note_text,
                        note.task_id,
                        SelectedTask.task_name,
                        SelectedList,
                        Widget
                    };
                    rootFrame.Navigate(typeof(NoteView), list);
                }
            }
        }

        /// <summary>
        /// The collection of Tasks to list for the user
        /// </summary>
        public ObservableCollection<TaskModel> Tasks
        {
            get => _tasks;
            set => Set(ref _tasks, value);
        }

        /// <summary>
        /// Game Bar widget to be passed around as we move pages
        /// </summary>
        public XboxGameBarWidget Widget
        {
            get => _widget;
            set => Set(ref _widget, value);
        }

        /// <summary>
        /// Returns to the Main list page
        /// </summary>
        public void GoBack()
        {
            rootFrame.Navigate(typeof(ListsView), Widget);
        }

        private async void AddNewTask(string value)
        {
            if (SelectedList == null || string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            try
            {
                TaskModel task = db.AddNewTask(value, SelectedList.id);
                if (task != null)
                {
                    Tasks.Insert(GetTaskIndex(task), task);
                    NewTaskName = "";
                    return;
                }
            }
            catch (SqliteException)
            {
            }

            await ShowTaskErrorAsync("The task could not be added.");
        }

        public async Task DeleteTaskAsync(TaskModel task)
        {
            try
            {
                if (db.DeleteTask(task))
                {
                    Tasks.Remove(task);
                }
                else
                {
                    GetTasks();
                }
            }
            catch (SqliteException)
            {
                await ShowTaskErrorAsync("The task could not be deleted.");
            }
        }

        private void GetTasks()
        {
            Tasks = db.GetTasks(SelectedList) ?? new ObservableCollection<TaskModel>();
        }

        public async Task UpdateTaskAsync(TaskModel task, bool isComplete)
        {
            int oldIndex = Tasks.IndexOf(task);
            if (oldIndex < 0 || task.is_complete == isComplete)
            {
                return;
            }

            DateTime updatedAt = DateTime.UtcNow;
            try
            {
                if (!db.UpdateTaskCompletion(task, isComplete, updatedAt))
                {
                    GetTasks();
                    return;
                }
            }
            catch (SqliteException)
            {
                await ShowTaskErrorAsync("The task could not be updated.");
                return;
            }

            task.last_updated = updatedAt;
            task.is_complete = isComplete;
            int newIndex = GetTaskIndex(task);
            if (newIndex != oldIndex)
            {
                Tasks.Move(oldIndex, newIndex);
            }
        }

        private int GetTaskIndex(TaskModel task)
        {
            int index = 0;
            foreach (TaskModel other in Tasks)
            {
                if (other == task)
                {
                    continue;
                }
                if (CompareTasks(other, task) >= 0)
                {
                    break;
                }
                index++;
            }
            return index;
        }

        private static int CompareTasks(TaskModel first, TaskModel second)
        {
            if (first.is_complete != second.is_complete)
            {
                return first.is_complete.CompareTo(second.is_complete);
            }

            int byDate = first.is_complete
                ? second.last_updated.CompareTo(first.last_updated)
                : first.created_date.CompareTo(second.created_date);
            if (byDate != 0)
            {
                return byDate;
            }
            return first.is_complete ? second.id.CompareTo(first.id) : first.id.CompareTo(second.id);
        }

        private static async Task ShowTaskErrorAsync(string message)
        {
            var dialog = new ContentDialog { Content = message, CloseButtonText = "OK" };
            await dialog.ShowAsync();
        }
    }
}


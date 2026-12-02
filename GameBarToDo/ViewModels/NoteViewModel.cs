using GameBarToDo.Helpers;
using GameBarToDo.Models;
using GameBarToDo.Views;
using Microsoft.Gaming.XboxGameBar;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace GameBarToDo.ViewModels
{
    public class NoteViewModel : Observable
    {
        private string _noteText;
        private string _noteSaveError;
        private ListModel _selectedList;
        private string _taskHeader;
        private int taskID;
        private XboxGameBarWidget _widget;
        private string queuedNoteText;
        private Task<bool> queuedSave = Task.FromResult(true);
        private bool goingBack;
        private readonly DispatcherTimer saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        private readonly SQLiteHelper db;
        private readonly Frame rootFrame;

        public NoteViewModel() : this(new SQLiteHelper(), Window.Current.Content as Frame)
        {
        }

        internal NoteViewModel(SQLiteHelper db, Frame rootFrame)
        {
            this.db = db;
            this.rootFrame = rootFrame;
            BackCommand = new RelayCommand(async () => await GoBackAsync());
            saveTimer.Tick += async (sender, args) => await SavePendingNoteAsync();
        }

        public RelayCommand BackCommand { get; private set; }

        public string NoteSaveError
        {
            get => _noteSaveError;
            private set => Set(ref _noteSaveError, value);
        }

        /// <summary>
        /// The text the user types for the Note
        /// </summary>
        public string NoteText
        {
            get => _noteText;
            set
            {
                if (_noteText == value)
                {
                    return;
                }
                Set(ref _noteText, value);
                saveTimer.Stop();
                saveTimer.Start();
            }
        }

        /// <summary>
        /// The ListModel object associated with the current note
        /// </summary>
        public ListModel SelectedList
        {
            get => _selectedList;
            set => Set(ref _selectedList, value);
        }

        /// <summary>
        /// The Task Name for the node used as the header
        /// </summary>
        public string TaskHeader
        {
            get => _taskHeader;
            set
            {
                if (value != _taskHeader && db.RenameTask(value, taskID))
                {
                    Set(ref _taskHeader, value);
                }
            }
        }

        public void LoadNote(int id, string text, string taskHeader)
        {
            saveTimer.Stop();
            taskID = id;
            queuedNoteText = text;
            Set(ref _noteText, text, nameof(NoteText));
            Set(ref _taskHeader, taskHeader, nameof(TaskHeader));
            NoteSaveError = null;
        }

        /// <summary>
        /// The Xbox Game Bar Widget to be passed around pages
        /// </summary>
        public XboxGameBarWidget Widget
        {
            get => _widget;
            set => Set(ref _widget, value);

        }

        /// <summary>
        /// Returns to the list of Tasks for the current List
        /// </summary>
        internal async Task GoBackAsync()
        {
            if (goingBack)
            {
                return;
            }
            goingBack = true;
            try
            {
                do
                {
                    if (!await SavePendingNoteAsync())
                    {
                        return;
                    }
                }
                while (NoteText != queuedNoteText || !queuedSave.IsCompleted || !queuedSave.Result);

                rootFrame.Navigate(typeof(TasksView), new List<object> { SelectedList, Widget });
            }
            finally
            {
                goingBack = false;
            }
        }

        /// <summary>
        /// Saves the current text after earlier writes have finished.
        /// </summary>
        public async Task<bool> SavePendingNoteAsync()
        {
            saveTimer.Stop();
            int id = taskID;
            if (id == 0)
            {
                return true;
            }

            string text = NoteText;
            if (text != queuedNoteText || (queuedSave.IsCompleted && !queuedSave.Result))
            {
                Task<bool> previous = queuedSave;
                queuedNoteText = text;
                queuedSave = Task.Run(async () =>
                {
                    await previous.ConfigureAwait(false);
                    try
                    {
                        return db.UpdateNote(text, id);
                    }
                    catch (SqliteException)
                    {
                        return false;
                    }
                });
            }

            Task<bool> pending = queuedSave;
            bool saved = await pending;
            if (id == taskID && pending == queuedSave)
            {
                NoteSaveError = saved ? null : "The note could not be saved.";
            }
            return saved;
        }
    }
}

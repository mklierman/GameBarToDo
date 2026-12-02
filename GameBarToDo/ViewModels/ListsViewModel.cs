using GameBarToDo.Helpers;
using GameBarToDo.Models;
using GameBarToDo.Views;
using Microsoft.Gaming.XboxGameBar;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace GameBarToDo.ViewModels
{
    public class ListsViewModel : Observable
    {
        private string _newListName;
        private ListModel _selectedList;
        private ObservableCollection<ListModel> _userLists;
        private XboxGameBarWidget _widget;
        private readonly SQLiteHelper db = new SQLiteHelper();
        private readonly Frame rootFrame = Window.Current.Content as Frame;

        public ListsViewModel()
        {
            NewListCommand = new RelayCommand<string>(AddNewList);
            LoadUserLists();
        }

        public RelayCommand<string> NewListCommand { get; set; }

        /// <summary>
        /// The name of a new List
        /// </summary>
        public string NewListName
        {
            get => _newListName;
            set => Set(ref _newListName, value);
        }

        /// <summary>
        /// The ListModel object for the item the user clicked on
        /// </summary>
        public ListModel SelectedList
        {
            get => _selectedList;
            set
            {
                Set(ref _selectedList, value);
                if (value != null)
                {
                    //Navigate to ListItem page
                    List<object> list = new List<object>
                    {
                        SelectedList,
                        Widget
                    };
                    rootFrame.Navigate(typeof(TasksView), list);
                }
            }
        }

        /// <summary>
        /// The collection of all the ListModel objects
        /// </summary>
        public ObservableCollection<ListModel> UserLists
        {
            get => _userLists;
            set => Set(ref _userLists, value);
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
        /// Adds the user defined list
        /// </summary>
        /// <param name="value"></param>
        private async void AddNewList(string value)
        {
            if (value != null && value.Length > 0)
            {
                NewListName = "";
                if (UserLists.Any(str => str.list_name.Equals(value)))
                {
                    ContentDialog listAlreadyExistsDialog = new ContentDialog
                    {
                        Content = string.Format("A list by the name {0} already exists.", value),
                        CloseButtonText = "Ok"
                    };
                    ContentDialogResult result = await listAlreadyExistsDialog.ShowAsync();
                }
                else if (value.Trim().Length > 0) //Prevent only spaces from being used as a name
                {
                    db.AddNewListToTable(value);
                    UserLists.Add(db.GetSpecificList(value));
                }
            }
        }

        /// <summary>
        /// Delete a List
        /// </summary>
        /// <param name="list">The List to be deleted</param>
        public async Task DeleteListAsync(ListModel list)
        {
            ContentDialog deleteConfirmationDialog = new ContentDialog
            {
                Title = string.Format("Delete {0} List", list.list_name),
                Content = string.Format("Are you sure you want to delete the {0} list? This cannot be undone.", list.list_name),
                PrimaryButtonText = "Delete",
                CloseButtonText = "Cancel"
            };

            ContentDialogResult result = await deleteConfirmationDialog.ShowAsync();

            if (result == ContentDialogResult.Primary)
            {
                try
                {
                    if (db.DeleteList(list))
                    {
                        UserLists.Remove(list);
                    }
                    else
                    {
                        LoadUserLists();
                    }
                }
                catch (SqliteException)
                {
                    var dialog = new ContentDialog { Content = "The list could not be deleted.", CloseButtonText = "OK" };
                    await dialog.ShowAsync();
                }
            }
        }

        /// <summary>
        /// Get all the lists
        /// </summary>
        private void LoadUserLists()
        {
            UserLists = db.GetUserLists() ?? new ObservableCollection<ListModel>();
        }
    }
}

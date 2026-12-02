
using GameBarToDo.Helpers;
using GameBarToDo.Models;
using GameBarToDo.ViewModels;
using GameBarToDo.Views;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel.Core;
using Windows.Storage;
using Windows.UI.Core;
using Windows.UI.Xaml.Controls;

namespace GameBarToDo.Tests.MSTest
{
    [TestClass]
    public class Tests
    {
        private string databasePath;
        private SQLiteHelper db;

        [TestInitialize]
        public void CreateDatabase()
        {
            databasePath = Path.Combine(ApplicationData.Current.TemporaryFolder.Path, Guid.NewGuid() + ".db");
            db = new SQLiteHelper(databasePath);
        }

        [TestCleanup]
        public void DeleteDatabase()
        {
            File.Delete(databasePath);
        }

        [TestMethod]
        public void TestAddingListToDatabase()
        {
            Assert.AreEqual("List created", db.AddNewListToTable("TestList"));
            Assert.AreEqual("A list by that name already exists.", db.AddNewListToTable("TestList"));
            Assert.AreEqual("TestList", db.GetUserLists().Single().list_name);
        }

        [TestMethod]
        public void AddingTasksWithTheSameNameReturnsTheInsertedRows()
        {
            ListModel first = AddList("First");
            ListModel second = AddList("Second");
            TaskModel firstTask = db.AddNewTask("Same name", first.id);
            TaskModel secondTask = db.AddNewTask("Same name", second.id);
            Assert.AreEqual(first.id, firstTask.list_id);
            Assert.AreEqual(second.id, secondTask.list_id);
            Assert.AreNotEqual(firstTask.id, secondTask.id);
            Assert.IsNull(db.AddNewTask("Same name", -1));
            Assert.AreEqual(firstTask.id, db.GetTasks(first).Single().id);
        }

        [TestMethod]
        public void AddingAndSavingANoteKeepsOneRowPerTask()
        {
            TaskModel task = db.AddNewTask("Task", AddList("Notes").id);
            Assert.IsNull(db.GetNote(task));
            NoteModel note = db.AddNewNoteToTable("TestNote", task.id);
            Assert.AreEqual(task.id, note.task_id);
            Assert.AreEqual("TestNote", note.note_text);
            Assert.IsTrue(db.UpdateNote("Edited note", task.id));
            NoteModel existing = db.AddNewNoteToTable("Replacement", task.id);
            Assert.AreEqual(note.id, existing.id);
            Assert.AreEqual("Edited note", existing.note_text);
            Assert.IsNull(db.AddNewNoteToTable("Missing task", -1));
        }

        [TestMethod]
        public void CompletingTasksOrdersThemWithoutOverwritingANewerTitle()
        {
            ListModel list = AddList("Tasks");
            TaskModel first = db.AddNewTask("First", list.id);
            TaskModel second = db.AddNewTask("Second", list.id);
            TaskModel third = db.AddNewTask("Third", list.id);
            DateTime time = DateTime.UtcNow;

            Assert.IsTrue(db.RenameTask("Renamed", first.id));
            Assert.IsTrue(db.UpdateTaskCompletion(first, true, time));
            Assert.IsTrue(db.UpdateTaskCompletion(second, true, time.AddMilliseconds(1)));
            CollectionAssert.AreEqual(new[] { third.id, second.id, first.id }, db.GetTasks(list).Select(task => task.id).ToArray());
            Assert.AreEqual("Renamed", db.GetSpecificTask(first.id).task_name);

            Assert.IsTrue(db.UpdateTaskCompletion(first, false, time.AddMilliseconds(2)));
            CollectionAssert.AreEqual(new[] { first.id, third.id, second.id }, db.GetTasks(list).Select(task => task.id).ToArray());
            Assert.IsTrue(db.DeleteTask(first));
            Assert.IsFalse(db.UpdateTaskCompletion(first, true, time));
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void AFailedParentDeleteRollsBackChildren(bool deleteList)
        {
            ListModel list = AddList("Delete");
            TaskModel task = db.AddNewTask("Task", list.id);
            NoteModel note = db.AddNewNoteToTable("Keep until delete succeeds", task.id);
            string parentTable = deleteList ? "Lists" : "Tasks";
            ExecuteSql($@"CREATE TRIGGER reject_delete BEFORE DELETE ON {parentTable}
                BEGIN SELECT RAISE(ABORT, 'test delete failure'); END;");
            Func<bool> delete = deleteList ? (Func<bool>)(() => db.DeleteList(list)) : () => db.DeleteTask(task);

            Assert.ThrowsException<SqliteException>(() => { delete(); });
            Assert.AreEqual(task.id, db.GetTasks(list).Single().id);
            Assert.AreEqual(note.id, db.GetNote(task).id);

            ExecuteSql("DROP TRIGGER reject_delete;");
            Assert.IsTrue(delete());
            Assert.IsFalse(delete());
            Assert.AreEqual(0, db.GetTasks(list).Count);
            Assert.IsNull(db.GetNote(task));
            Assert.AreEqual(deleteList ? 0 : 1, db.GetUserLists().Count);
        }

        [TestMethod]
        public void InitializingAnExistingDatabasePreservesItsRows()
        {
            ListModel list = AddList("Existing data");
            TaskModel task = db.AddNewTask("Task", list.id);
            NoteModel note = db.AddNewNoteToTable("Note", task.id);
            ExecuteSql(@"DROP INDEX IX_Tasks_Open; DROP INDEX IX_Tasks_Completed;
                DROP INDEX IX_Tasks_List; DROP INDEX IX_Notes_Task;");
            db = new SQLiteHelper(databasePath);
            Assert.IsTrue(db.InitializeDatabase());
            Assert.AreEqual(list.id, db.GetUserLists().Single().id);
            Assert.AreEqual(task.id, db.GetTasks(list).Single().id);
            Assert.AreEqual(note.id, db.GetNote(task).id);
        }

        [TestMethod]
        public Task RenamedListKeepsItsHeaderAfterReturningFromANote()
        {
            return RunOnUIThreadAsync(async () =>
            {
                ListModel list = AddList("Original");
                db.AddNewTask("Task", list.id);
                var frame = new Frame();
                var navigations = RecordNavigation(frame);
                var tasks = new TasksViewModel(db, frame) { SelectedList = list };

                tasks.ListHeader = "Renamed";
                tasks.SelectedTask = tasks.Tasks.Single();

                var openNote = navigations.Single();
                Assert.AreEqual(typeof(NoteView), openNote.Page);
                var note = new NoteViewModel(db, frame) { SelectedList = (ListModel)openNote.Parameters[3] };
                note.LoadNote((int)openNote.Parameters[1], (string)openNote.Parameters[0], (string)openNote.Parameters[2]);
                await note.GoBackAsync();

                Assert.AreEqual(2, navigations.Count);
                var returned = navigations[1];
                Assert.AreEqual(typeof(TasksView), returned.Page);
                var returnedTasks = new TasksViewModel(db, frame) { SelectedList = (ListModel)returned.Parameters[0] };
                Assert.AreEqual("Renamed", returnedTasks.ListHeader);
                Assert.AreEqual("Renamed", db.GetUserLists().Single().list_name);
            });
        }

        [TestMethod]
        public Task BackWaitsForPendingNoteWritesAndSavesTheLatestEdit()
        {
            return RunOnUIThreadAsync(async () =>
            {
                var frame = new Frame();
                var navigations = RecordNavigation(frame);
                TaskModel task = db.AddNewTask("Task", AddList("Notes").id);
                db.AddNewNoteToTable("Original", task.id);
                var note = new NoteViewModel(db, frame);
                note.LoadNote(task.id, "Original", task.task_name);
                Task<bool> originalSave;
                Task back;
                bool backWaited;

                using (var connection = CreateConnection())
                {
                    connection.Open();
                    // Hold the SQLite write lock until Back has queued the latest edit.
                    using (var transaction = connection.BeginTransaction())
                    {
                        note.NoteText = "First edit";
                        originalSave = note.SavePendingNoteAsync();
                        note.NoteText = "Second edit";
                        note.NoteText = "Latest edit";
                        back = note.GoBackAsync();
                        backWaited = !back.IsCompleted && navigations.Count == 0;
                        transaction.Commit();
                    }
                }

                Assert.IsTrue(await originalSave);
                await back;
                Assert.IsTrue(backWaited);
                Assert.AreEqual(typeof(TasksView), navigations.Single().Page);
                Assert.AreEqual("Latest edit", db.GetNote(task).note_text);
            });
        }

        [TestMethod]
        public Task FailedNoteSaveKeepsEditsAndBackRetriesTheWrite()
        {
            return RunOnUIThreadAsync(async () =>
            {
                var frame = new Frame();
                var navigations = RecordNavigation(frame);
                TaskModel task = db.AddNewTask("Task", AddList("Notes").id);
                db.AddNewNoteToTable("Original", task.id);
                var note = new NoteViewModel(db, frame);
                note.LoadNote(task.id, "Original", task.task_name);
                ExecuteSql(@"CREATE TRIGGER reject_note_save BEFORE UPDATE ON Notes
                    BEGIN SELECT RAISE(ABORT, 'test note save failure'); END;");

                note.NoteText = "Unsaved edit";
                await note.GoBackAsync();
                Assert.AreEqual(0, navigations.Count);
                Assert.AreEqual("Unsaved edit", note.NoteText);
                Assert.IsFalse(string.IsNullOrEmpty(note.NoteSaveError));
                Assert.AreEqual("Original", db.GetNote(task).note_text);

                ExecuteSql("DROP TRIGGER reject_note_save;");
                await note.GoBackAsync();
                Assert.AreEqual(typeof(TasksView), navigations.Single().Page);
                Assert.AreEqual("Unsaved edit", db.GetNote(task).note_text);
                Assert.IsNull(note.NoteSaveError);
            });
        }

        private static List<(Type Page, List<object> Parameters)> RecordNavigation(Frame frame)
        {
            var navigations = new List<(Type Page, List<object> Parameters)>();
            frame.Navigating += (sender, args) =>
            {
                navigations.Add((args.SourcePageType, (List<object>)args.Parameter));
                args.Cancel = true;
            };
            return navigations;
        }

        private static async Task RunOnUIThreadAsync(Func<Task> test)
        {
            var dispatcher = CoreApplication.MainView.CoreWindow.Dispatcher;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            await dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                try
                {
                    await test();
                    completion.SetResult(true);
                }
                catch (Exception exception)
                {
                    completion.SetException(exception);
                }
            });
            await completion.Task;
        }

        private ListModel AddList(string name)
        {
            Assert.AreEqual("List created", db.AddNewListToTable(name));
            return db.GetSpecificList(name);
        }

        private void ExecuteSql(string sql)
        {
            using (var connection = CreateConnection())
            {
                connection.Open();
                using (var command = new SqliteCommand(sql, connection))
                {
                    command.ExecuteNonQuery();
                }
            }
        }

        private SqliteConnection CreateConnection()
        {
            var connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
            return new SqliteConnection(connectionString);
        }
    }
}

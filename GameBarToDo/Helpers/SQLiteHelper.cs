using GameBarToDo.Models;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using Windows.Storage;

namespace GameBarToDo.Helpers
{
    public class SQLiteHelper
    {
        private readonly string connectionString;
        private bool tablesCreated = false;

        public SQLiteHelper() : this(Path.Combine(ApplicationData.Current.LocalFolder.Path, "GameBarToDo.db"))
        {
        }

        public SQLiteHelper(string databasePath)
        {
            connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                ForeignKeys = true
            }.ToString();
            InitializeDatabase();
        }

        /// <summary>
        /// Create needed tables if they don't already exist
        /// </summary>
        /// <returns>True or False</returns>
        public bool InitializeDatabase()
        {
            try
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();

                    string createTables = @"CREATE TABLE IF NOT EXISTS Lists (
                    id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL,
                    list_name TEXT NOT NULL,
                    created_date DEFAULT CURRENT_TIMESTAMP,
                    last_updated DEFAULT CURRENT_TIMESTAMP
                    );

                    CREATE TABLE IF NOT EXISTS Tasks (
                    id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL,
                    list_id INTEGER,
                    task_name TEXT NOT NULL,
                    is_complete BIT NOT NULL,
                    created_date DEFAULT CURRENT_TIMESTAMP,
                    last_updated DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY(list_id) REFERENCES Lists(id)
                    );

                    CREATE TABLE IF NOT EXISTS Notes (
                    id INTEGER PRIMARY KEY AUTOINCREMENT NOT NULL,
                    task_id INTEGER,
                    note_text TEXT NOT NULL,
                    created_date DEFAULT CURRENT_TIMESTAMP,
                    last_updated DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY(task_ID) REFERENCES Tasks(id)
                    );

                    CREATE INDEX IF NOT EXISTS IX_Tasks_Open ON Tasks(list_id, created_date, id) WHERE is_complete = 0;
                    CREATE INDEX IF NOT EXISTS IX_Tasks_Completed ON Tasks(list_id, last_updated DESC, id DESC) WHERE is_complete = 1;
                    CREATE INDEX IF NOT EXISTS IX_Tasks_List ON Tasks(list_id);
                    CREATE INDEX IF NOT EXISTS IX_Notes_Task ON Notes(task_id);";

                    using (SqliteCommand createTable = new SqliteCommand(createTables, db))
                    {
                        createTable.ExecuteNonQuery();
                    }
                    tablesCreated = true;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        //Make sure we don't have repeat lists
        private bool CheckIfListExistsByName(string listName)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db =
                   new SqliteConnection(connectionString))
                {
                    db.Open();
                    string selectScript = "Select count(*) from Lists where list_name = @listName";

                    SqliteCommand selectCommand = new SqliteCommand(selectScript, db);
                    selectCommand.Parameters.AddWithValue("@listName", listName);

                    return (long)selectCommand.ExecuteScalar() == 1;
                }
            }
            return false;
        }

        /// <summary>
        /// User types in a new list name. We add this to the table here.
        /// </summary>
        /// <param name="listName">List to be added</param>
        /// <returns>Success or failure message as string</returns>
        public string AddNewListToTable(string listName)
        {
            if (CheckIfListExistsByName(listName))
            {
                return "A list by that name already exists.";
            }
            else if (tablesCreated)
            {
                using (SqliteConnection db =
                   new SqliteConnection(connectionString))
                {
                    db.Open();
                    string insertScript = "INSERT INTO Lists (list_name) VALUES (@listName)";

                    SqliteCommand insertStuff = new SqliteCommand(insertScript, db);
                    insertStuff.Parameters.AddWithValue("@listName", listName);

                    insertStuff.ExecuteNonQuery();

                    return "List created";
                }
            }

            return "Something went wrong";
        }

        /// <summary>
        /// User types in a new task while inside a list.
        /// </summary>
        /// <param name="taskName">Task to be added</param>
        /// <param name="listID">ListID for Task to be added to</param>
        /// <returns>The inserted task, or null if no task was inserted.</returns>
        public TaskModel AddNewTask(string taskName, int listID)
        {
            if (!tablesCreated || string.IsNullOrWhiteSpace(taskName))
            {
                return null;
            }

            using (var db = new SqliteConnection(connectionString))
            {
                db.Open();
                using (var transaction = db.BeginTransaction())
                using (var command = db.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"INSERT INTO Tasks (list_id, task_name, is_complete)
                        SELECT id, @taskName, 0 FROM Lists WHERE id = @listID;";
                    command.Parameters.AddWithValue("@taskName", taskName);
                    command.Parameters.AddWithValue("@listID", listID);
                    if (command.ExecuteNonQuery() == 0)
                    {
                        return null;
                    }

                    command.CommandText = "SELECT * FROM Tasks WHERE id = last_insert_rowid();";
                    TaskModel task;
                    using (var reader = command.ExecuteReader())
                    {
                        task = reader.Read() ? ReadTask(reader) : null;
                    }
                    transaction.Commit();
                    return task;
                }
            }
        }

        /// <summary>
        /// Adds a row to the Notes table
        /// </summary>
        /// <param name="noteText">The Note text to be added</param>
        /// <param name="taskID">The taskID the Note should be added to</param>
        /// <returns>A NoteModel object of the newly created note_text</returns>
        public NoteModel AddNewNoteToTable(string noteText, int taskID)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db =
                   new SqliteConnection(connectionString))
                {
                    db.Open();
                    string insertScript = @"INSERT INTO Notes (task_id, note_text)
                        SELECT id, @noteText FROM Tasks WHERE id = @taskID
                        AND NOT EXISTS (SELECT 1 FROM Notes WHERE task_id = @taskID);";

                    SqliteCommand insertStuff = new SqliteCommand(insertScript, db);
                    insertStuff.Parameters.AddWithValue("@taskID", taskID);
                    insertStuff.Parameters.AddWithValue("@noteText", noteText);
                    insertStuff.ExecuteNonQuery();
                }
                return GetNote(taskID);
            }
            else
            {
                return null;
            }
        }

        /// <summary>
        /// Get a collection of the Main Lists
        /// </summary>
        /// <returns>Collection of ListModel objects</returns>
        public ObservableCollection<ListModel> GetUserLists()
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string selectScript = "Select * from Lists;";
                    SqliteCommand command = new SqliteCommand(selectScript, db);
                    SqliteDataReader reader = command.ExecuteReader();
                    ObservableCollection<ListModel> result = new ObservableCollection<ListModel>();
                    while (reader.Read())
                    {
                        ListModel listModel = new ListModel
                        {
                            id = Convert.ToInt32(reader["id"]),
                            list_name = Convert.ToString(reader["list_name"]),
                            created_date = Convert.ToDateTime(reader["created_date"]),
                            last_updated = Convert.ToDateTime(reader["last_updated"])
                        };
                        result.Add(listModel);
                    }
                    return result;
                }
            }
            return null;
        }

        /// <summary>
        /// Returns a ListModel object for the given list name
        /// </summary>
        /// <param name="listName">The name of the list to be returned</param>
        /// <returns>A ListModel object</returns>
        public ListModel GetSpecificList(string listName)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string selectScript = "Select * from Lists where list_name = @listName LIMIT 1;";
                    SqliteCommand command = new SqliteCommand(selectScript, db);
                    command.Parameters.AddWithValue("@listName", listName);
                    SqliteDataReader reader = command.ExecuteReader();
                    ListModel listModel = new ListModel();
                    while (reader.Read())
                    {
                        listModel.id = Convert.ToInt32(reader["id"]);
                        listModel.list_name = Convert.ToString(reader["list_name"]);
                        listModel.created_date = Convert.ToDateTime(reader["created_date"]);
                        listModel.last_updated = Convert.ToDateTime(reader["last_updated"]);
                    }
                    return listModel;
                }
            }
            return null;
        }

        /// <summary>
        /// Gets a Task by Name
        /// </summary>
        /// <param name="taskName">The name of the Task to get</param>
        /// <returns>A TaskModel object</returns>
        public TaskModel GetSpecificTask(string taskName)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string selectScript = "Select * from Tasks where task_name = @taskName ORDER BY id desc LIMIT 1;";
                    SqliteCommand command = new SqliteCommand(selectScript, db);

                    command.Parameters.AddWithValue("@taskName", taskName);
                    SqliteDataReader reader = command.ExecuteReader();
                    TaskModel listItemModel = new TaskModel();
                    while (reader.Read())
                    {
                        listItemModel.id = Convert.ToInt32(reader["id"]);
                        listItemModel.task_name = Convert.ToString(reader["task_name"]);
                        listItemModel.created_date = Convert.ToDateTime(reader["created_date"]);
                        listItemModel.list_id = Convert.ToInt32(reader["list_id"]);
                        listItemModel.is_complete = Convert.ToBoolean(reader["is_complete"]);
                        listItemModel.last_updated = Convert.ToDateTime(reader["last_updated"]);
                    }
                    return listItemModel;
                }
            }

            return null;
        }

        /// <summary>
        /// Gets a Task by ID
        /// </summary>
        /// <param name="taskName">The ID of the Task to get</param>
        /// <returns>A TaskModel object</returns>
        public TaskModel GetSpecificTask(int taskID)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string selectScript = "SELECT * FROM Tasks WHERE id = @taskID;";
                    SqliteCommand command = new SqliteCommand(selectScript, db);

                    command.Parameters.AddWithValue("@taskID", taskID);
                    SqliteDataReader reader = command.ExecuteReader();
                    TaskModel listItemModel = new TaskModel();
                    while (reader.Read())
                    {
                        listItemModel.id = Convert.ToInt32(reader["id"]);
                        listItemModel.task_name = Convert.ToString(reader["task_name"]);
                        listItemModel.created_date = Convert.ToDateTime(reader["created_date"]);
                        listItemModel.list_id = Convert.ToInt32(reader["list_id"]);
                        listItemModel.is_complete = Convert.ToBoolean(reader["is_complete"]);
                        listItemModel.last_updated = Convert.ToDateTime(reader["last_updated"]);
                    }
                    return listItemModel;
                }
            }

            return null;
        }

        /// <summary>
        /// Gets all Tasks for a given List
        /// </summary>
        /// <param name="listName">The name of the list to get Tasks for</param>
        /// <returns>Collection of TaskModel objects</returns>
        public ObservableCollection<TaskModel> GetTasks(ListModel listName)
        {
            if (tablesCreated)
            {
                using (var db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    using (var transaction = db.BeginTransaction(deferred: true))
                    using (var command = db.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.Parameters.AddWithValue("@list_id", listName.id);
                        command.CommandText = @"SELECT * FROM Tasks WHERE list_id = @list_id AND is_complete = 0
                            ORDER BY created_date, id;
                            SELECT * FROM Tasks WHERE list_id = @list_id AND is_complete = 1
                            ORDER BY last_updated DESC, id DESC;";
                        var result = new ObservableCollection<TaskModel>();
                        using (var reader = command.ExecuteReader())
                        {
                            do
                            {
                                while (reader.Read())
                                {
                                    result.Add(ReadTask(reader));
                                }
                            }
                            while (reader.NextResult());
                        }
                        transaction.Commit();
                        return result;
                    }
                }
            }
            return null;
        }

        private static TaskModel ReadTask(SqliteDataReader reader)
        {
            return new TaskModel
            {
                id = Convert.ToInt32(reader["id"]),
                task_name = Convert.ToString(reader["task_name"]),
                created_date = Convert.ToDateTime(reader["created_date"], CultureInfo.InvariantCulture),
                is_complete = Convert.ToBoolean(reader["is_complete"]),
                list_id = Convert.ToInt32(reader["list_id"]),
                last_updated = Convert.ToDateTime(reader["last_updated"], CultureInfo.InvariantCulture)
            };
        }

        /// <summary>
        /// Gets a NoteModel object by Task name or ID
        /// </summary>
        /// <param name="taskName">Name of Task to get Note for</param>
        /// <param name="taskID">ID of the Task to get Note for</param>
        /// <returns>A NoteModel object</returns>
        public NoteModel GetNote(TaskModel taskName, int taskID = -1)
        {
            return GetNote(taskID >= 0 ? taskID : taskName?.id ?? -1);
        }

        private NoteModel GetNote(int taskID)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string selectScript = "SELECT * FROM Notes WHERE task_id = @task_id ORDER BY id DESC LIMIT 1;";
                    SqliteCommand command = new SqliteCommand(selectScript, db);
                    command.Parameters.AddWithValue("@task_id", taskID);
                    SqliteDataReader reader = command.ExecuteReader();
                    NoteModel result = null;
                    while (reader.Read())
                    {
                        NoteModel noteModel = new NoteModel
                        {
                            id = Convert.ToInt32(reader["id"]),
                            task_id = Convert.ToInt32(reader["task_id"]),
                            note_text = Convert.ToString(reader["note_text"]),
                            created_date = Convert.ToDateTime(reader["created_date"]),
                            last_updated = Convert.ToDateTime(reader["last_updated"])
                        };
                        result = noteModel;
                    }
                    return result;
                }
            }
            return null;
        }

        /// <summary>
        /// Renames a List
        /// </summary>
        /// <param name="listModel">The ListModel object to be renamed</param>
        /// <returns>True or False</returns>
        public bool RenameList(string newListName, int ListID)
        {
            if (tablesCreated && !string.IsNullOrWhiteSpace(newListName))
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string updateScript = @"UPDATE Lists SET list_name = @new_name, last_updated = CURRENT_TIMESTAMP
                        WHERE id = @id AND NOT EXISTS (
                            SELECT 1 FROM Lists WHERE list_name = @new_name AND id <> @id
                        );";
                    SqliteCommand command = new SqliteCommand(updateScript, db);
                    command.Parameters.AddWithValue("@new_name", newListName);
                    command.Parameters.AddWithValue("@id", ListID);
                    return Convert.ToBoolean(command.ExecuteNonQuery());
                }
            }
            return false;
        }

        public bool UpdateList(ListModel listModel)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string updateScript = "Update Lists set list_name = @new_name where id = @id;";
                    SqliteCommand command = new SqliteCommand(updateScript, db);
                    command.Parameters.AddWithValue("@new_name", listModel.list_name);
                    command.Parameters.AddWithValue("@id", listModel.id);
                    return Convert.ToBoolean(command.ExecuteNonQuery());
                }
            }
            return false;
        }

        /// <summary>
        /// Saves the completion state for a Task in the specified list.
        /// </summary>
        public bool UpdateTaskCompletion(TaskModel task, bool isComplete, DateTime updatedAtUtc)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    const string sql = @"UPDATE Tasks SET is_complete = @is_complete, last_updated = @updated_at
                        WHERE id = @id AND list_id = @list_id;";
                    using (var command = new SqliteCommand(sql, db))
                    {
                        command.Parameters.AddWithValue("@is_complete", isComplete);
                        command.Parameters.AddWithValue("@updated_at",
                            updatedAtUtc.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture));
                        command.Parameters.AddWithValue("@id", task.id);
                        command.Parameters.AddWithValue("@list_id", task.list_id);
                        return command.ExecuteNonQuery() == 1;
                    }
                }
            }
            return false;
        }

        /// <summary>
        /// Renames a Task
        /// </summary>
        /// <param name="taskModel">The Taskmodel object to be renamed</param>
        /// <returns>True or False</returns>
        public bool RenameTask(string newTaskName, int TaskID)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string updateScript = "UPDATE Tasks set task_name = @new_name where id = @TaskID; ";
                    SqliteCommand command = new SqliteCommand(updateScript, db);
                    command.Parameters.AddWithValue("@new_name", newTaskName);
                    command.Parameters.AddWithValue("@TaskID", TaskID);
                    return Convert.ToBoolean(command.ExecuteNonQuery());
                }
            }
            return false;
        }

        /// <summary>
        /// Updates the content of a note_text
        /// </summary>
        /// <param name="note_text">The string content of the note_text</param>
        /// <param name="TaskID">The ID of the Task containing the note_text</param>
        /// <returns>Success bool</returns>
        public bool UpdateNote(string note_text, int TaskID)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string updateScript = "UPDATE Notes SET note_text = @note_text, last_updated = CURRENT_TIMESTAMP where task_id = @TaskID; ";
                    SqliteCommand command = new SqliteCommand(updateScript, db);
                    command.Parameters.AddWithValue("@note_text", note_text);
                    command.Parameters.AddWithValue("@TaskID", TaskID);
                    return Convert.ToBoolean(command.ExecuteNonQuery());
                }
            }
            return false;
        }

        public bool DeleteList(ListModel listModel)
        {
            return DeleteWithChildren(listModel.id,
                @"DELETE FROM Notes WHERE task_id IN (SELECT id FROM Tasks WHERE list_id = @id);
                  DELETE FROM Tasks WHERE list_id = @id;",
                "DELETE FROM Lists WHERE id = @id;");
        }

        /// <summary>
        /// Deletes a Task from the db
        /// </summary>
        /// <param name="taskModel">Task to be deleted</param>
        /// <returns>Success bool</returns>
        public bool DeleteTask(TaskModel taskModel)
        {
            return DeleteWithChildren(taskModel.id, "DELETE FROM Notes WHERE task_id = @id;",
                "DELETE FROM Tasks WHERE id = @id;");
        }

        /// <summary>
        /// Deletes a Note from the db
        /// </summary>
        /// <param name="noteModel">Note to be deleted</param>
        /// <returns>Success bool</returns>
        public bool DeleteItemNote(NoteModel noteModel)
        {
            if (tablesCreated)
            {
                using (SqliteConnection db = new SqliteConnection(connectionString))
                {
                    db.Open();
                    string deleteScript = "Delete from Notes where id = @id;";
                    SqliteCommand command = new SqliteCommand(deleteScript, db);
                    command.Parameters.AddWithValue("@id", noteModel.id);
                    return Convert.ToBoolean(command.ExecuteNonQuery());
                }
            }
            return false;
        }

        private bool DeleteWithChildren(int id, string deleteChildren, string deleteParent)
        {
            if (!tablesCreated)
            {
                return false;
            }

            using (var db = new SqliteConnection(connectionString))
            {
                db.Open();
                using (var transaction = db.BeginTransaction())
                using (var command = db.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.Parameters.AddWithValue("@id", id);
                    command.CommandText = deleteChildren;
                    command.ExecuteNonQuery();
                    command.CommandText = deleteParent;
                    if (command.ExecuteNonQuery() != 1)
                    {
                        return false;
                    }

                    transaction.Commit();
                    return true;
                }
            }
        }
    }
}

using System;
using DocsTagger.Models;
using DocsTagger.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DocsTagger.Tests
{
    public sealed class SqliteSchemaMigrationTests : IDisposable
    {
        private readonly FakeAppPaths _paths = new();
        private readonly FakeLog _log = new();
        private readonly FakeUserContext _user = new();

        [Fact]
        public void Migration_V1ToV2_NormalizesTagsAndPaths()
        {
            CreateV1Database(_paths.DatabasePath);

            var repository = new SqliteDocumentRepository(_paths.DatabasePath, DocumentSource.Local, _log, _user, new PathService());
            repository.Initialize();

            var loaded = Assert.Single(repository.GetAll());
            Assert.Equal(new[] { "important_now" }, loaded.Tags.ToArray());
            Assert.Equal(TargetKind.File, loaded.Kind);
            Assert.Equal(2, ViewUserVersion(_paths.DatabasePath));
        }

        private static int ViewUserVersion(string path)
        {
            using var connection = new SqliteConnection("Data Source=" + path);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version;";
            return Convert.ToInt32(command.ExecuteScalar());
        }

        private static void CreateV1Database(string path)
        {
            using var connection = new SqliteConnection("Data Source=" + path);
            connection.Open();
            Execute(connection, "CREATE TABLE documents (id TEXT PRIMARY KEY, name TEXT NOT NULL, unc_path TEXT NOT NULL, path_key TEXT NOT NULL, description TEXT NOT NULL DEFAULT '', is_folder INTEGER NOT NULL DEFAULT 0, created_at TEXT NOT NULL, updated_at TEXT NOT NULL, created_by TEXT NOT NULL DEFAULT '', updated_by TEXT NOT NULL DEFAULT '');");
            Execute(connection, "CREATE UNIQUE INDEX ux_documents_path_key ON documents(path_key);");
            Execute(connection, "CREATE TABLE tags (id TEXT PRIMARY KEY, name TEXT NOT NULL, name_key TEXT NOT NULL UNIQUE);");
            Execute(connection, "CREATE TABLE document_tags (document_id TEXT NOT NULL REFERENCES documents(id) ON DELETE CASCADE, tag_id TEXT NOT NULL REFERENCES tags(id) ON DELETE CASCADE, PRIMARY KEY (document_id, tag_id));");
            Execute(connection, "CREATE TABLE audit_log (id INTEGER PRIMARY KEY, occurred_at TEXT NOT NULL, user_name TEXT NOT NULL, machine_name TEXT NOT NULL, action TEXT NOT NULL, document_id TEXT NOT NULL DEFAULT '', path TEXT NOT NULL DEFAULT '', details_json TEXT NOT NULL DEFAULT '');");
            Execute(connection, "PRAGMA user_version = 1;");
            Execute(connection, "INSERT INTO documents (id, name, unc_path, path_key, created_at, updated_at, created_by, updated_by) VALUES ('d1', 'Report.docx', 'C:\\Docs\\REPORT.DOCX', 'C:\\DOCS\\REPORT.DOCX', '2020-01-01T00:00:00', '2020-01-01T00:00:00', 'u', 'u');");
            Execute(connection, "INSERT INTO tags (id, name, name_key) VALUES ('t1', 'Important Now', 'Important Now'), ('t2', 'important now', 'important now');");
            Execute(connection, "INSERT INTO document_tags (document_id, tag_id) VALUES ('d1', 't1'), ('d1', 't2');");
        }

        private static void Execute(SqliteConnection connection, string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        public void Dispose() => _paths.Dispose();
    }
}

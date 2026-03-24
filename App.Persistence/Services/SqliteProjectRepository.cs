using System.Text.Json;
using App.Core.Contracts;
using App.Core.Interfaces;
using Microsoft.Data.Sqlite;

namespace App.Persistence.Services;

public sealed class SqliteProjectRepository : IProjectRepository
{
    private readonly string _connectionString;

    public SqliteProjectRepository(string dbPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString();
        EnsureSchema();
    }

    public async Task SaveProjectAsync(ProjectDefinition project, CancellationToken cancellationToken = default)
    {
        const string sql = """
INSERT INTO projects (id, name, slug, updated_at_utc, payload_json)
VALUES ($id, $name, $slug, $updated, $payload)
ON CONFLICT(id) DO UPDATE SET
  name = excluded.name,
  slug = excluded.slug,
  updated_at_utc = excluded.updated_at_utc,
  payload_json = excluded.payload_json;
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", project.Id.ToString());
        cmd.Parameters.AddWithValue("$name", project.Name);
        cmd.Parameters.AddWithValue("$slug", project.Slug);
        cmd.Parameters.AddWithValue("$updated", project.UpdatedAtUtc.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(project));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<ProjectDefinition?> GetProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT payload_json FROM projects WHERE id = $id;";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", projectId.ToString());

        var payload = (string?)await cmd.ExecuteScalarAsync(cancellationToken);
        return payload is null
            ? null
            : JsonSerializer.Deserialize<ProjectDefinition>(payload);
    }

    public async Task<IReadOnlyList<ProjectDefinition>> ListProjectsAsync(CancellationToken cancellationToken = default)
    {
        const string sql = "SELECT payload_json FROM projects ORDER BY updated_at_utc DESC;";
        var result = new List<ProjectDefinition>();

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var payload = reader.GetString(0);
            var project = JsonSerializer.Deserialize<ProjectDefinition>(payload);
            if (project is not null)
            {
                result.Add(project);
            }
        }

        return result;
    }

    private void EnsureSchema()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
CREATE TABLE IF NOT EXISTS projects (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  slug TEXT NOT NULL,
  updated_at_utc TEXT NOT NULL,
  payload_json TEXT NOT NULL
);
""";
        cmd.ExecuteNonQuery();
    }
}

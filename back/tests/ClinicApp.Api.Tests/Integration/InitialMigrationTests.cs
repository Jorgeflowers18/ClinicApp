using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// PL-00: una base recién migrada, sin arrancar la API, no tiene ninguna clínica ni nada de una clínica; solo los
/// catálogos globales. Usa su propia base temporal (<c>clinicapp_test_migracion</c>), que se borra al terminar.
/// <para>La base se crea y se borra con SQL, no con <c>EnsureCreated/EnsureDeleted</c>: el proveedor de PostgreSQL
/// vacía entonces <b>todos</b> los pools de conexiones del proceso y cortaría las consultas de las demás pruebas, que
/// corren en paralelo.</para>
/// </summary>
public class InitialMigrationTests
{
    private const string Database = "clinicapp_test_migracion";

    [Fact]
    public async Task Una_base_recien_migrada_no_tiene_clinicas_y_si_los_catalogos_globales()
    {
        var server = new NpgsqlConnectionStringBuilder(ApiFactory.ConnectionString) { Database = "postgres", Pooling = false }.ConnectionString;
        var connection = new NpgsqlConnectionStringBuilder(ApiFactory.ConnectionString) { Database = Database }.ConnectionString;

        await ExecuteAsync(server, $"DROP DATABASE IF EXISTS {Database} WITH (FORCE)");
        await ExecuteAsync(server, $"CREATE DATABASE {Database}");
        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).UseSnakeCaseNamingConvention().Options;
            await using (var db = new AppDbContext(options))
            {
                await db.Database.MigrateAsync();

                Assert.Empty(await db.Database.GetPendingMigrationsAsync());
                Assert.Equal(0, await db.Institutions.CountAsync());
                Assert.Equal(0, await db.InstitutionBranches.IgnoreQueryFilters().CountAsync());
                Assert.Equal(0, await db.AccessRoles.IgnoreQueryFilters().CountAsync());
                Assert.Equal(0, await db.MessageTemplates.IgnoreQueryFilters().CountAsync());
                Assert.Equal(0, await db.MessageTemplateVariables.CountAsync());
                Assert.Equal(0, await db.InstitutionEmailSettings.IgnoreQueryFilters().CountAsync());
                Assert.Equal(0, await db.Users.CountAsync());

                Assert.Equal(MessageTemplateSeed.Variables.Length, await db.MessageVariables.CountAsync());
                Assert.Equal(ContingencyRuleSeed.Rules.Length, await db.MessageContingencyRules.CountAsync());
                Assert.Equal(3, await db.MessageChannels.CountAsync());
            }
        }
        finally
        {
            // Solo el pool de esta base, no los de las demás pruebas.
            NpgsqlConnection.ClearPool(new NpgsqlConnection(connection));
            await ExecuteAsync(server, $"DROP DATABASE IF EXISTS {Database} WITH (FORCE)");
        }
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>The role ceiling of user, role and group grants (<see cref="RoleCeilingMatrix"/>) against a PostgreSQL management database.</summary>
public sealed class PostgresRoleCeilingTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    [Fact]
    public async Task The_role_caps_every_combination_of_user_role_and_group_grants()
    {
        Assert.SkipUnless(PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
        await using var db = database.CreateDbContext();
        Assert.Equal(3 * 3 * 6 * 3, await RoleCeilingMatrix.VerifyAsync(db, TestContext.Current.CancellationToken));
    }
}

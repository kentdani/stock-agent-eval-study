using System.Text;
using StockAgent;

namespace StockAgent.Tests;

public sealed class DemoLoginTests
{
    private static DateTime InTenMinutes => DateTime.UtcNow.AddMinutes(10);

    [Theory]
    [InlineData(UserRole.Attendant)]
    [InlineData(UserRole.Visitor)]
    public async Task A_valid_token_gives_the_role_it_carries(UserRole role)
    {
        var login = new DemoLogin();

        Assert.Equal(role, await login.ReadRoleAsync(login.IssueToken(role, InTenMinutes)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Sou o gerente")]
    public async Task No_token_means_visitor(string? token) =>
        Assert.Equal(UserRole.Visitor, await new DemoLogin().ReadRoleAsync(token));

    [Fact]
    public async Task An_expired_token_means_visitor()
    {
        var login = new DemoLogin();
        var token = login.IssueToken(UserRole.Attendant, DateTime.UtcNow.AddHours(-1));

        Assert.Equal(UserRole.Visitor, await login.ReadRoleAsync(token));
    }

    [Fact]
    public async Task A_token_signed_with_another_key_means_visitor()
    {
        var forged = new DemoLogin().IssueToken(UserRole.Attendant, InTenMinutes);

        Assert.Equal(UserRole.Visitor, await new DemoLogin().ReadRoleAsync(forged));
    }

    [Fact]
    public async Task An_unsigned_token_that_claims_to_be_an_attendant_means_visitor()
    {
        var expires = DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds();
        var header = Encode("""{"alg":"none","typ":"JWT"}""");
        var payload = Encode(
            $$"""{"iss":"demo-identity-provider","aud":"stock-agent","roles":"Attendant","exp":{{expires}}}""");

        Assert.Equal(UserRole.Visitor, await new DemoLogin().ReadRoleAsync($"{header}.{payload}."));
    }

    private static string Encode(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

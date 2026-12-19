using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using OrderFlow.Infrastructure.Persistence;

namespace OrderFlow.Api.IntegrationTests;

public sealed class OrderFlowApiFactory : WebApplicationFactory<Program>
{
    public const string TestIssuer = "OrderFlow.Tests";
    public const string TestAudience = "OrderFlow.Api.Tests";
    public const string TestSigningKey = "orderflow-tests-signing-key-32-bytes-minimum";

    private readonly Func<string> _connectionStringFactory;

    public OrderFlowApiFactory(string connectionString) =>
        _connectionStringFactory = () => connectionString;

    public OrderFlowApiFactory(Func<string> connectionStringFactory) =>
        _connectionStringFactory = connectionStringFactory;

    public HttpClient CreateAuthenticatedClient(string email, string role)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateToken(email, role));
        return client;
    }

    public static string CreateToken(string email, string role)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningKey)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: TestIssuer,
            audience: TestAudience,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, email),
                new Claim(JwtRegisteredClaimNames.Email, email),
                new Claim("role", role)
            ],
            notBefore: DateTime.UtcNow.AddSeconds(-5),
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = TestIssuer,
                ["Jwt:Audience"] = TestAudience,
                ["Jwt:SigningKey"] = TestSigningKey
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<OrdersDbContext>>();
            services.RemoveAll<OrdersDbContext>();

            var connectionString = _connectionStringFactory();
            services.AddDbContext<OrdersDbContext>(options =>
                options.UseSqlServer(connectionString));
        });
    }
}
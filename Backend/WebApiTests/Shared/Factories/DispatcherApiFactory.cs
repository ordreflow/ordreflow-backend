using System.Net.Http.Headers;
using Application;
using Application.Interfaces;
using Core.Tools.OperationResult;
using Domain.Aggregate;
using Domain.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace WebApiTests.Shared.Factories;

/// <summary>
/// Hosts the real API pipeline (routing, authentication, authorization policies, mapping) with recording
/// dispatchers instead of the application layer, so endpoint tests check the HTTP contract only.
/// </summary>
public sealed class DispatcherApiFactory : WebApplicationFactory<Program>
{
    public RecordingCommandDispatcher Commands { get; } = new();
    public RecordingQueryDispatcher Queries { get; } = new();
    public InMemoryAccounts Employees { get; } = new();

    public DispatcherApiFactory()
    {
        Environment.SetEnvironmentVariable("JWT_SECRET", new string('x', 64));
        Environment.SetEnvironmentVariable("ADMIN_EMAIL", " ");
        Environment.SetEnvironmentVariable("ADMIN_PASSWORD", " ");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICommandDispatcher>();
            services.AddSingleton<ICommandDispatcher>(Commands);
            services.RemoveAll<IQueryDispatcher>();
            services.AddSingleton<IQueryDispatcher>(Queries);
            services.RemoveAll<IEmployeeAccessRepository>();
            services.AddSingleton<IEmployeeAccessRepository>(Employees);
        });

    public void Reset()
    {
        Commands.Reset();
        Queries.Reset();
    }

    public HttpClient Anonymous() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    /// <summary>A client signed in as the employee, who is registered for the authorization policies.</summary>
    public HttpClient ClientFor(Employee employee)
    {
        Employees.Add(employee);
        var client = Anonymous();
        var token = Services.GetRequiredService<IAccessTokenGenerator>().Generate(employee).Value;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}

/// <summary>Records the last command and returns a prepared result.</summary>
public sealed class RecordingCommandDispatcher : ICommandDispatcher
{
    public object? LastCommand { get; private set; }
    public Result NextResult { get; set; } = Result.Success();
    public object? NextValueResult { get; set; }

    public void Reset()
    {
        LastCommand = null;
        NextResult = Result.Success();
        NextValueResult = null;
    }

    public Task<Result> DispatchAsync<TCommand>(TCommand command)
    {
        LastCommand = command;
        return Task.FromResult(NextResult);
    }

    public Task<Result<TValue>> DispatchAsync<TCommand, TValue>(TCommand command, CancellationToken cancellationToken = default)
    {
        LastCommand = command;
        return Task.FromResult((Result<TValue>)(NextValueResult ?? throw new InvalidOperationException("No result prepared.")));
    }
}

/// <summary>Records the last query and returns a prepared result.</summary>
public sealed class RecordingQueryDispatcher : IQueryDispatcher
{
    public object? LastQuery { get; private set; }
    public object? NextResult { get; set; }

    public void Reset()
    {
        LastQuery = null;
        NextResult = null;
    }

    public Task<TResult> DispatchAsync<TQuery, TResult>(TQuery query)
    {
        LastQuery = query;
        return Task.FromResult((TResult)(NextResult ?? throw new InvalidOperationException("No result prepared.")));
    }
}

/// <summary>
/// Every endpoint-contract test class shares this collection: the factories set process-wide environment
/// variables while the host starts, so they must not start in parallel with other API hosts.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EndpointContractCollection : ICollectionFixture<DispatcherApiFactory>
{
    public const string Name = "Endpoint contracts";
}

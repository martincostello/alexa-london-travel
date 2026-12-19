// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Amazon.Lambda.Core;
using MartinCostello.LondonTravel.Skill.Extensions;
using MartinCostello.LondonTravel.Skill.Intents;
using MartinCostello.LondonTravel.Skill.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry.Trace;

namespace MartinCostello.LondonTravel.Skill;

/// <summary>
/// A class representing the AWS Lambda function entry-point for the London Travel Amazon Alexa skill.
/// </summary>
public class AlexaFunction : IAsyncDisposable, IDisposable
{
    private readonly Func<SkillRequest, ILambdaContext, Task<SkillResponse>> _handlerCore;
    private bool _disposed;
    private FunctionHandler? _handler;
    private ILogger? _logger;
    private ServiceProvider? _serviceProvider;
    private TracerProvider? _tracerProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="AlexaFunction"/> class.
    /// </summary>
    public AlexaFunction()
    {
        _handlerCore = HandlerCoreAsync;
    }

    /// <summary>
    /// Finalizes an instance of the <see cref="AlexaFunction"/> class.
    /// </summary>
    ~AlexaFunction()
    {
        Dispose(false);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    public virtual async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            if (_serviceProvider is { })
            {
                await _serviceProvider.DisposeAsync();
            }

            _disposed = true;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Handles a request to the skill as an asynchronous operation.
    /// </summary>
    /// <param name="request">The skill request.</param>
    /// <param name="context">The Lambda request context.</param>
    /// <returns>
    /// A <see cref="Task{TResult}"/> representing the asynchronous operation to get the skill's response.
    /// </returns>
    public Task<SkillResponse> HandlerAsync(SkillRequest request, ILambdaContext context)
    {
        EnsureInitialized();
        return OpenTelemetry.Instrumentation.AWSLambda.AWSLambdaWrapper.TraceAsync(
            _tracerProvider,
            _handlerCore,
            request,
            context);
    }

    /// <summary>
    /// Initializes the skill as an asynchronous operation.
    /// </summary>
    /// <returns>
    /// A <see cref="Task{TResult}"/> representing the asynchronous operation to initialize the skill.
    /// </returns>
    [MemberNotNull(nameof(_serviceProvider))]
    public Task<bool> InitializeAsync()
    {
        _serviceProvider ??= CreateServiceProvider();

        // Resolve the services needed to handle requests during initialization. Any service
        // that is missing is resolved on every call so that initialization can be retried.
        _tracerProvider ??= _serviceProvider.GetRequiredService<TracerProvider>();
        _handler ??= _serviceProvider.GetRequiredService<FunctionHandler>();
        _logger ??= _serviceProvider.GetRequiredService<ILogger<AlexaFunction>>();

        return Task.FromResult(true);
    }

    internal static bool IsRunningInAwsLambda()
        => Environment.GetEnvironmentVariable("AWS_LAMBDA_FUNCTION_NAME") is { Length: > 0 } &&
           Environment.GetEnvironmentVariable("AWS_REGION") is { Length: > 0 };

    /// <summary>
    /// Configures the <see cref="ConfigurationBuilder"/> to use.
    /// </summary>
    /// <param name="builder">The configuration builder to configure.</param>
    protected virtual void Configure(ConfigurationBuilder builder)
    {
        builder.AddJsonFile("appsettings.json", optional: true)
               .AddEnvironmentVariables();

        if (IsRunningInAwsLambda())
        {
            builder.AddSecretsManager();
        }
    }

    /// <summary>
    /// Configures the <see cref="IServiceCollection"/> to use.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    protected virtual void ConfigureServices(IServiceCollection services)
    {
        var builder = new ConfigurationBuilder();

        Configure(builder);

        var configuration = builder.Build();

        services.AddOptions();
        services.Configure<SkillConfiguration>(configuration.GetSection("Skill"));

        services.AddLogging((builder) =>
        {
            builder.AddConfiguration(configuration.GetSection("Logging"));
            builder.AddJsonConsole();

            builder.AddOpenTelemetry((options) =>
            {
                options.IncludeFormattedMessage = true;
                options.IncludeScopes = true;

                options.SetResourceBuilder(SkillTelemetry.ResourceBuilder);
            });
        });

        services.AddHttpClients();
        services.AddTelemetry(configuration);

        services.AddSingleton<AlexaSkill>();
        services.AddSingleton<FunctionHandler>();
        services.AddSingleton<IntentFactory>();
        services.AddSingleton<IValidateOptions<SkillConfiguration>, ValidateSkillConfiguration>();
        services.AddSingleton((p) => p.GetRequiredService<IOptions<SkillConfiguration>>().Value);
        services.AddSingleton<IConfiguration>(configuration);

        services.AddSingleton<EmptyIntent>();
        services.AddSingleton<HelpIntent>();
        services.AddSingleton<UnknownIntent>();

        services.AddSingleton<CommuteIntent>();
        services.AddSingleton<DisruptionIntent>();
        services.AddSingleton<StatusIntent>();
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                _serviceProvider?.Dispose();
            }

            _disposed = true;
        }
    }

    private async Task<SkillResponse> HandlerCoreAsync(SkillRequest request, ILambdaContext context)
    {
        var handler = _handler!;
        var logger = _logger!;

        using var activity = SkillTelemetry.ActivitySource.StartActivity("Skill Request");

        if (activity is { })
        {
            activity.SetTag("alexa.request.id", request.Request.RequestId);
            activity.SetTag("alexa.request.locale", request.Request.Locale);
            activity.SetTag("alexa.request.type", request.Request.Type);

            if (request.Request is IntentRequest intent)
            {
                activity.SetTag("alexa.request.intent.name", intent.Intent?.Name);

                if (intent.Intent?.Slots is { Count: > 0 } slots)
                {
                    string[] values = new string[slots.Count];
                    int index = 0;

                    foreach (var slot in slots.Values)
                    {
                        values[index++] = string.Concat(slot.Name, "=", slot.Value);
                    }

                    activity.SetTag("alexa.request.intent.slots", values);
                }
            }

            if (request.Context?.System is { } system)
            {
                activity.SetTag("alexa.context.system.application.id", system.Application?.ApplicationId);
                activity.SetTag("alexa.context.system.user.id", system.User?.UserId);
            }
        }

        Log.InvokingSkillRequest(logger, request.Request.Type);

        // Await the handler so that the activity is not stopped until the request has been handled
        return await handler.HandleAsync(request);
    }

    private ServiceProvider CreateServiceProvider()
    {
        var services = new ServiceCollection();

        ConfigureServices(services);

        return services.BuildServiceProvider();
    }

    [MemberNotNull(nameof(_handler))]
    [MemberNotNull(nameof(_logger))]
    [MemberNotNull(nameof(_serviceProvider))]
    [MemberNotNull(nameof(_tracerProvider))]
    private void EnsureInitialized()
    {
        if (_serviceProvider is null || _tracerProvider is null || _handler is null || _logger is null)
        {
            throw new InvalidOperationException($"The function has not been initialized.");
        }
    }
}

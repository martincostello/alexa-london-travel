// Copyright (c) Martin Costello, 2017. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using Amazon.Lambda.TestUtilities;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using JustEat.HttpClientInterception;
using MartinCostello.LondonTravel.Skill.Extensions;
using MartinCostello.LondonTravel.Skill.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;

namespace MartinCostello.LondonTravel.Skill;

public class AlexaFunctionTests(ITestOutputHelper outputHelper) : FunctionTests(outputHelper)
{
    [Fact]
    public async Task Cannot_Invoke_Function_If_Application_Id_Incorrect()
    {
        // Arrange
        await using var function = await CreateFunctionAsync();
        var context = new TestLambdaContext();

        var request = CreateIntentRequest("AMAZON.HelpIntent");
        request.Session.Application.ApplicationId = "not-my-skill-id";

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => function.HandlerAsync(request, context));

        // Assert
        exception.Message.ShouldBe("Request application Id 'not-my-skill-id' and configured skill Id 'my-skill-id' mismatch.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("____")]
    [InlineData("qps-Ploc")]
    public async Task Can_Invoke_Function_If_Locale_Is_Invalid(string? locale)
    {
        // Arrange
        await using var function = await CreateFunctionAsync();
        var context = new TestLambdaContext();

        var request = CreateIntentRequest("AMAZON.HelpIntent");
        request.Request.Locale = locale!;

        // Act
        var actual = await function.HandlerAsync(request, context);

        // Assert
        var response = AssertResponse(actual, shouldEndSession: false);

        response.OutputSpeech.ShouldNotBeNull();
        response.OutputSpeech.Type.ShouldBe("SSML");
    }

    [Fact]
    public async Task Cannot_Invoke_Function_With_System_Failure()
    {
        // Arrange
        await using var function = await CreateFunctionAsync();
        var context = new TestLambdaContext();

        var error = new SystemExceptionRequest()
        {
            Error = new()
            {
                Message = "Internal error.",
                Type = AlexaErrorType.InternalError,
            },
            ErrorCause = new()
            {
                RequestId = "my-request-id",
            },
        };

        var request = CreateRequest(error);

        // Act
        var actual = await function.HandlerAsync(request, context);

        // Assert
        var response = AssertResponse(actual);

        response.Card.ShouldBeNull();
        response.Reprompt.ShouldBeNull();

        response.OutputSpeech.ShouldNotBeNull();
        response.OutputSpeech.Type.ShouldBe("SSML");
        response.OutputSpeech.Ssml.ShouldBe("<speak>Sorry, something went wrong.</speak>");
    }

    [Fact]
    public async Task Can_Invoke_Function_If_Skill_Id_Valid()
    {
        // Arrange
        var secretsManager = Substitute.For<IAmazonSecretsManager>();

        ConfigureSecret(secretsManager, "alexa-london-travel/OTEL_EXPORTER_OTLP_HEADERS", $"Authorization=Basic secret-key");
        ConfigureSecret(secretsManager, "alexa-london-travel/Skill__SkillId", "secret-skill-id");
        ConfigureSecret(secretsManager, "alexa-london-travel/Skill__TflApplicationKey", "secret-tfl-app-id");
        ConfigureSecret(secretsManager, "alexa-london-travel/Skill__TflApplicationId", "secret-tfl-app-key");

        using var function = new TestAlexaFunctionWithSecrets(secretsManager, Interceptor, OutputHelper);

        _ = await function.InitializeAsync();

        var context = new TestLambdaContext();

        var request = CreateIntentRequest("AMAZON.HelpIntent");
        request.Session.Application.ApplicationId = "secret-skill-id";

        // Act
        var actual = await function.HandlerAsync(request, context);

        // Assert
        var response = AssertResponse(actual, shouldEndSession: false);

        response.OutputSpeech.ShouldNotBeNull();
        response.OutputSpeech.Type.ShouldBe("SSML");
    }

    [Fact]
    public async Task Can_Invoke_Function_If_Secret_Has_No_String_Value()
    {
        // Arrange
        var secretsManager = Substitute.For<IAmazonSecretsManager>();

        ConfigureSecret(secretsManager, "alexa-london-travel/OTEL_EXPORTER_OTLP_HEADERS", null);
        ConfigureSecret(secretsManager, "alexa-london-travel/Skill__SkillId", "secret-skill-id");
        ConfigureSecret(secretsManager, "alexa-london-travel/Skill__TflApplicationKey", "secret-tfl-app-id");
        ConfigureSecret(secretsManager, "alexa-london-travel/Skill__TflApplicationId", "secret-tfl-app-key");

        using var function = new TestAlexaFunctionWithSecrets(secretsManager, Interceptor, OutputHelper);

        _ = await function.InitializeAsync();

        var context = new TestLambdaContext();

        var request = CreateIntentRequest("AMAZON.HelpIntent");
        request.Session.Application.ApplicationId = "secret-skill-id";

        // Act
        var actual = await function.HandlerAsync(request, context);

        // Assert
        var response = AssertResponse(actual, shouldEndSession: false);

        response.OutputSpeech.ShouldNotBeNull();
        response.OutputSpeech.Type.ShouldBe("SSML");
    }

    [Fact]
    public async Task Cannot_Invoke_Function_If_Not_Initialized()
    {
        // Arrange
        await using var function = new TestAlexaFunction(Interceptor, OutputHelper);
        var context = new TestLambdaContext();

        var request = CreateIntentRequest("AMAZON.HelpIntent");

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => function.HandlerAsync(request, context));

        // Assert
        exception.Message.ShouldBe("The function has not been initialized.");
    }

    [Theory]
    [InlineData(typeof(TracerProvider))]
    [InlineData(typeof(SkillConfiguration))]
    [InlineData(typeof(ILogger<AlexaFunction>))]
    public async Task Can_Retry_Initialization_If_A_Service_Cannot_Be_Resolved(Type serviceType)
    {
        // Arrange
        await using var function = new TestAlexaFunctionWithFailure(serviceType, Interceptor, OutputHelper);
        var context = new TestLambdaContext();

        var request = CreateIntentRequest("AMAZON.HelpIntent");

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            function.InitializeAsync);

        // Assert
        exception.Message.ShouldBe($"Failed to resolve {serviceType.Name}.");

        // Act
        exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => function.HandlerAsync(request, context));

        // Assert
        exception.Message.ShouldBe("The function has not been initialized.");

        // Act
        bool initialized = await function.InitializeAsync();

        // Assert
        initialized.ShouldBeTrue();

        // Act
        var actual = await function.HandlerAsync(request, context);

        // Assert
        var response = AssertResponse(actual, shouldEndSession: false);

        response.OutputSpeech.ShouldNotBeNull();
        response.OutputSpeech.Type.ShouldBe("SSML");
    }

    private static void ConfigureSecret(IAmazonSecretsManager secretsManager, string id, string? value)
    {
        secretsManager.GetSecretValueAsync(Arg.Is<GetSecretValueRequest>((p) => p != null && p.SecretId == id), Arg.Any<CancellationToken>())
                      .Returns(Task.FromResult(new GetSecretValueResponse() { SecretString = value }));
    }

    protected sealed class TestAlexaFunctionWithSecrets(
        IAmazonSecretsManager secretsManager,
        HttpClientInterceptorOptions interceptor,
        ITestOutputHelper outputHelper) : TestAlexaFunction(interceptor, outputHelper)
    {
        protected override void Configure(ConfigurationBuilder builder)
        {
            base.Configure(builder);
            builder.AddSecretsManager(secretsManager);
        }

        protected override void ConfigureServices(IServiceCollection services)
        {
            base.ConfigureServices(services);
            services.AddLogging((p) => p.AddOpenTelemetry((r) => r.AddOtlpExporter()));
        }
    }

    protected sealed class TestAlexaFunctionWithFailure(
        Type serviceType,
        HttpClientInterceptorOptions interceptor,
        ITestOutputHelper outputHelper) : TestAlexaFunction(interceptor, outputHelper)
    {
        private bool _failed;

        protected override void ConfigureServices(IServiceCollection services)
        {
            base.ConfigureServices(services);

            // Replace the service with one that fails the first time it is resolved
            var descriptor = services.LastOrDefault((p) => p.ServiceType == serviceType);

            Func<IServiceProvider, object> factory =
                descriptor?.ImplementationFactory ??
                ((p) => new Logger<AlexaFunction>(p.GetRequiredService<ILoggerFactory>()));

            if (descriptor is not null)
            {
                services.Remove(descriptor);
            }

            services.AddSingleton(serviceType, (p) =>
            {
                if (!_failed)
                {
                    _failed = true;
                    throw new InvalidOperationException($"Failed to resolve {serviceType.Name}.");
                }

                return factory(p);
            });
        }
    }
}

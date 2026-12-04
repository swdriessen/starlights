using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration.Drivers.Characters.Notifications;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Authentication;
using Starlights.Integration.Eventing;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.Modules.Identity.Data;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class ClientEventListenerTests(TestContext testContext)
{
    private IntegrationTestEnvironment _environment = null!;
    private IntegrationHost _host = null!;
    private IdentityDriver _identity = null!;
    private BrowserRequestHandler _writes = null!;
    private CharacterNotificationsDriver _driver = null!;
    private HttpClient _owner = null!;
    private Guid _ownerId;

    [TestInitialize]
    public async Task Initialize()
    {
        _environment = new IntegrationTestEnvironment();
        _host = CreateBuilder(_environment).Build();
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IdentityContext>()
                .Database.EnsureCreatedAsync(_host.CancellationToken);
        }
        _identity = _host.GetDriver<IdentityDriver>();
        _writes = _host.Services.GetRequiredService<BrowserRequestHandler>();
        _driver = _host.GetDriver<CharacterNotificationsDriver>();
        _ownerId = await _identity.CreateAccount();
        _owner = await _identity.SignIn();
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        _owner?.Dispose();
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
        if (_environment is not null)
        {
            await _environment.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task CreationListener_ReceivesOnlyCommittedOwnerCreationsWithMinimalPayload()
    {
        await _identity.CreateAccount("other");
        using var other = await _identity.SignIn("other");
        await using var ownEvents = await _driver.ListenAsync<CharacterCreatedNotification>(_owner);
        await using var otherEvents = await _driver.ListenAsync<CharacterCreatedNotification>(other);
        await using var wire = await _host.ListenAsync<Dictionary<string, JsonElement>>(
            _owner, "/api/characters/notifications", "CharacterCreated");

        using var rejected = await _writes.PostJson(_owner, "/api/characters", CreationRequest(new string('x', 101)));
        rejected.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var otherCreate = await _writes.PostJson(other, "/api/characters", CreationRequest("Other first"));
        otherCreate.StatusCode.Should().Be(HttpStatusCode.Created);
        var otherFirst = await otherCreate.Content.ReadFromJsonAsync<CreateCharacterResponse>(_host.CancellationToken);
        Assert.IsNotNull(otherFirst);
        using var ownCreate = await _writes.PostJson(_owner, "/api/characters", CreationRequest("Owner"));
        ownCreate.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ownCreate.Content.ReadFromJsonAsync<CreateCharacterResponse>(_host.CancellationToken);
        Assert.IsNotNull(created);
        using var markerCreate = await _writes.PostJson(other, "/api/characters", CreationRequest("Other marker"));
        markerCreate.StatusCode.Should().Be(HttpStatusCode.Created);
        var marker = await markerCreate.Content.ReadFromJsonAsync<CreateCharacterResponse>(_host.CancellationToken);
        Assert.IsNotNull(marker);

        // Later own-group events bound each connection's observation of earlier cross-owner sends.
        await ownEvents.EnsureObservationAsync(item => item.CharacterId == created.Id,
            cancellationToken: testContext.CancellationToken);
        await otherEvents.EnsureObservationAsync(item => item.CharacterId == marker.Id,
            cancellationToken: testContext.CancellationToken);
        var payloads = await wire.EnsureObservationAsync(item => item["characterId"].GetGuid() == created.Id,
            cancellationToken: testContext.CancellationToken);

        ownEvents.Received.Select(item => item.CharacterId).Should().Equal(created.Id);
        otherEvents.Received.Select(item => item.CharacterId).Should().Equal(otherFirst.Id, marker.Id);
        payloads.Should().ContainSingle().Which.Keys.Should().Equal("characterId");
        var saved = await ReadCreated(created.Id);
        Assert.IsNotNull(saved);
        saved.Name.Should().Be("Owner");
        saved.OwnerId.Should().Be(_ownerId);
    }

    [TestMethod]
    [DataRow("io")]
    [DataRow("cancelled")]
    [DataRow("disposed")]
    public async Task CreationNotification_ExpectedDeliveryFailurePreservesCommittedCreation(string failureKind)
    {
        Exception failure = failureKind switch
        {
            "io" => new IOException("Simulated notification delivery failure."),
            "cancelled" => new OperationCanceledException("Simulated notification delivery cancellation."),
            "disposed" => new ObjectDisposedException("Simulated notification transport"),
            _ => throw new ArgumentOutOfRangeException(nameof(failureKind))
        };
        var observed = Guid.Empty;
        var notifications = new CharacterCreationNotificationsProbe(async (ownerId, characterId) =>
        {
            ownerId.Should().Be(_ownerId);
            var stored = await ReadCreated(characterId);
            stored.Should().NotBeNull("creation must commit before attempting the notification");
            observed = characterId;
            throw failure;
        });
        await RestartHost(services => services.AddSingleton<ICharacterBuildNotifications>(notifications));

        using var response = await _writes.PostJson(_owner, "/api/characters", CreationRequest("Persisted despite delivery failure"));

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<CreateCharacterResponse>(_host.CancellationToken);
        Assert.IsNotNull(created);
        observed.Should().Be(created.Id);
        var saved = await ReadCreated(created.Id);
        Assert.IsNotNull(saved);
        saved.Name.Should().Be("Persisted despite delivery failure");
        saved.OwnerId.Should().Be(_ownerId);
    }

    [TestMethod]
    public async Task CreationNotification_FailedCommitDoesNotPublishSuccess()
    {
        var attempts = 0;
        var notifications = new CharacterCreationNotificationsProbe((_, _) =>
        {
            Interlocked.Increment(ref attempts);
            return Task.CompletedTask;
        });
        var failure = new CharacterCreationCommitFailure();
        await RestartHost(services =>
        {
            services.AddSingleton<ICharacterBuildNotifications>(notifications);
            services.ConfigureDbContext<CharactersContext>((_, options) => options.AddInterceptors(failure));
        });

        using var response = await _writes.PostJson(_owner, "/api/characters", CreationRequest("Failed commit"));

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        failure.AttemptedCharacterId.Should().NotBeEmpty();
        attempts.Should().Be(0);
        var saved = await ReadCreated(failure.AttemptedCharacterId);
        saved.Should().BeNull();
    }

    [TestMethod]
    public async Task Listener_FiltersCharactersRevisionsAndCounts_WithBufferedIndependentWaits()
    {
        // arrange
        await using var listener = await _driver.ListenAsync<CharacterChangedNotification>(_owner);
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var first = listener.EnsureObservationAsync(
            item => item.CharacterId == firstId && item.Revision == 1 && item.Status == CharacterChangeStatus.Ready,
            count: 2, cancellationToken: testContext.CancellationToken);
        var second = listener.EnsureObservationAsync(item => item.CharacterId == secondId,
            cancellationToken: testContext.CancellationToken);

        // act
        await Send(firstId, 1, "pending");
        await Send(secondId, 1, "ready");
        await Send(firstId, 2, "ready");
        await Send(firstId, 1, "ready");
        await Send(firstId, 1, "ready");
        var firstEvents = await first;
        var secondEvents = await second;
        var replay = await listener.EnsureObservationAsync(
            item => item.CharacterId == firstId && item.Revision == 1 && item.Status == CharacterChangeStatus.Ready,
            count: 2, cancellationToken: testContext.CancellationToken);

        // assert
        firstEvents.Should().HaveCount(2).And.OnlyContain(item => item.CharacterId == firstId && item.Revision == 1);
        secondEvents.Should().ContainSingle().Which.CharacterId.Should().Be(secondId);
        replay.Should().Equal(firstEvents);
        listener.Received.Should().HaveCount(5);
        listener.ClearInvocations();
        listener.Received.Should().BeEmpty();
        await Send(firstId, 3, "ready");
        var next = await listener.EnsureObservationAsync(cancellationToken: testContext.CancellationToken);
        next.Should().ContainSingle().Which.Revision.Should().Be(3);
    }

    [TestMethod]
    public async Task Listener_IsolatesRealOwnerSessions()
    {
        // arrange
        var otherId = await _identity.CreateAccount("other");
        using var other = await _identity.SignIn("other");
        await using var ownerListener = await _driver.ListenAsync<CharacterChangedNotification>(_owner);
        await using var otherListener = await _driver.ListenAsync<CharacterChangedNotification>(other);
        var firstCharacter = Guid.NewGuid();
        var secondCharacter = Guid.NewGuid();
        var notifications = _host.Services.GetRequiredService<ICharacterBuildNotifications>();

        // act
        await notifications.ChangedAsync(_ownerId, firstCharacter, 1, "pending");
        await notifications.ChangedAsync(otherId, secondCharacter, 1, "pending");
        await notifications.ChangedAsync(_ownerId, firstCharacter, 1, "ready");
        await notifications.ChangedAsync(otherId, secondCharacter, 1, "ready");
        var ownEvents = await ownerListener.EnsureObservationAsync(count: 2, cancellationToken: testContext.CancellationToken);
        var otherEvents = await otherListener.EnsureObservationAsync(count: 2, cancellationToken: testContext.CancellationToken);

        // assert
        ownEvents.Should().OnlyContain(item => item.CharacterId == firstCharacter);
        otherEvents.Should().OnlyContain(item => item.CharacterId == secondCharacter);
        ownerListener.Received.Should().HaveCount(2);
        otherListener.Received.Should().HaveCount(2);
    }

    [TestMethod]
    public async Task Listener_ReportsTimeoutCounts_CancelsAndRejectsClearingAnActiveWait()
    {
        // arrange
        await using var listener = await _driver.ListenAsync<CharacterChangedNotification>(_owner);
        var characterId = Guid.NewGuid();
        await Send(characterId, 1, "pending");
        await listener.EnsureObservationAsync(cancellationToken: testContext.CancellationToken);

        // act
        var timeout = await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            listener.EnsureObservationAsync(item => item.CharacterId == characterId, count: 2,
                timeout: TimeSpan.FromMilliseconds(100), cancellationToken: testContext.CancellationToken));
        using var cancellation = new CancellationTokenSource();
        var pending = listener.EnsureObservationAsync(item => item.Status == CharacterChangeStatus.Ready,
            cancellationToken: cancellation.Token);
        var clear = Assert.ThrowsExactly<InvalidOperationException>(listener.ClearInvocations);
        cancellation.Cancel();

        // assert
        timeout.Message.Should().Contain(nameof(CharacterChangedNotification)).And.Contain("matched 1 of 2").And.Contain("received 1");
        clear.Message.Should().Contain("active");
        await Assert.ThrowsAsync<OperationCanceledException>(() => pending);
        listener.ClearInvocations();
        listener.Received.Should().BeEmpty();
    }

    [TestMethod]
    public async Task Listener_DisposalWakesWaits_WithoutDisposingTheBrowser()
    {
        // arrange
        await using var listener = await _driver.ListenAsync(_owner);
        var pending = listener.EnsureObservationAsync<CharacterChangedNotification>(cancellationToken: testContext.CancellationToken);

        // act
        await listener.DisposeAsync();
        var exception = await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => pending);
        using var response = await _owner.GetAsync("/api/identity/session", _host.CancellationToken);

        // assert
        exception.ObjectName.Should().Contain("EventListener");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [TestMethod]
    public async Task Listener_RejectsAnonymousForeignAndCrossHostClients()
    {
        // arrange
        using var anonymous = _host.CreateBrowserClient();
        using var foreign = new HttpClient();
        await using var otherEnvironment = new IntegrationTestEnvironment();
        await using var otherHost = CreateBuilder(otherEnvironment).Build();
        using var crossHost = otherHost.CreateBrowserClient();

        // act
        var unauthorized = await Assert.ThrowsAsync<HttpRequestException>(() => _driver.ListenAsync(anonymous));
        var foreignClient = Assert.ThrowsExactly<ArgumentException>(() => _driver.ListenAsync(foreign));
        var wrongHost = Assert.ThrowsExactly<ArgumentException>(() => _driver.ListenAsync(crossHost));

        // assert
        unauthorized.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        foreignClient.Message.Should().Contain("created by this host");
        wrongHost.Message.Should().Contain("created by this host");
    }

    [TestMethod]
    public async Task Listener_RejectsForeignOriginsAndNegotiationRedirectsBeforeForwardingCredentials()
    {
        // arrange
        var probe = _host.Services.GetRequiredService<ListenerTransportProbe>();
        var before = probe.AntiforgeryRequests;

        // act
        var direct = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            _host.ListenAsync<CharacterChangedNotification>(_owner, "https://elsewhere.invalid/hub", "CharacterChanged"));
        var afterDirect = probe.AntiforgeryRequests;
        var redirect = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            _host.ListenAsync<CharacterChangedNotification>(_owner, "/listener-probe", "CharacterChanged"));

        // assert
        direct.Message.Should().Contain("origin");
        afterDirect.Should().Be(before);
        redirect.ToString().Should().Contain("origin");
        probe.AntiforgeryRequests.Should().Be(before + 1);
        probe.ForeignRequests.Should().Be(0);
    }

    [TestMethod]
    public async Task Listener_MalformedPayloadsFaultPendingAndFutureWaits()
    {
        // arrange
        var id = Guid.NewGuid().ToString();
        string[] payloads =
        [
            $$"""{"revision":1,"status":"ready"}""",
            $$"""{"characterId":"{{id}}","status":"ready"}""",
            $$"""{"characterId":"{{id}}","revision":1}""",
            """{"characterId":"invalid","revision":1,"status":"ready"}""",
            """{"characterId":"00000000-0000-0000-0000-000000000000","revision":1,"status":"ready"}""",
            $$"""{"characterId":"{{id}}","revision":-1,"status":"ready"}""",
            $$"""{"characterId":"{{id}}","revision":"invalid","status":"ready"}""",
            $$"""{"characterId":"{{id}}","revision":1,"status":"unknown"}""",
            $$"""{"characterId":"{{id}}","revision":1,"status":"Ready"}""",
            $$"""{"characterId":"{{id}}","revision":1,"status":1}"""
        ];
        var hub = _host.Services.GetRequiredService<IHubContext<CharacterNotificationsHub>>();
        foreach (var json in payloads)
        {
            await using var listener = await _driver.ListenAsync<CharacterChangedNotification>(_owner);
            var pending = listener.EnsureObservationAsync(cancellationToken: testContext.CancellationToken);

            // act
            await hub.Clients.All.SendAsync("CharacterChanged", JsonSerializer.Deserialize<JsonElement>(json), _host.CancellationToken);
            var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => pending);
            var subsequent = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
                listener.EnsureObservationAsync(cancellationToken: testContext.CancellationToken));

            // assert
            exception.InnerException.Should().NotBeNull();
            subsequent.Message.Should().Contain("listener failed");
            listener.Received.Should().BeEmpty();
        }
    }

    [TestMethod]
    public async Task Listener_TransportDisconnectionFailsTheObservation()
    {
        // arrange
        await using var listener = await _driver.ListenAsync(_owner);
        var pending = listener.EnsureObservationAsync<CharacterChangedNotification>(item => item.Status == CharacterChangeStatus.Ready,
            cancellationToken: testContext.CancellationToken);

        // act
        _host.Services.GetRequiredService<ListenerTransportProbe>().DisconnectListeners();
        await Send(Guid.NewGuid(), 1, "pending");
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => pending);

        // assert
        exception.Message.Should().Contain("listener failed");
        exception.InnerException.Should().NotBeNull();
    }

    [TestMethod]
    public async Task Listener_BufferOverflowFailsRatherThanDroppingEvents()
    {
        // arrange
        await using var listener = await _driver.ListenAsync(_owner);
        var id = Guid.NewGuid();
        var pending = listener.EnsureObservationAsync<CharacterChangedNotification>(_ => false, cancellationToken: testContext.CancellationToken);
        var notifications = _host.Services.GetRequiredService<ICharacterBuildNotifications>();

        // act
        for (var revision = 0; revision <= 10000; revision++)
        {
            if (revision % 2 == 0)
            {
                await notifications.CreatedAsync(_ownerId, id);
            }
            else
            {
                await Send(id, revision, "pending");
            }
        }
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => pending);

        // assert
        exception.InnerException.Should().BeOfType<InvalidOperationException>()
            .Which.Message.Should().Contain("10000-event buffer");
        listener.Received.Should().HaveCount(10000);
    }

    [TestMethod]
    public async Task Listener_CapturesAllTypesOnOneConnection_WithBufferedAndIndependentTypedWaits()
    {
        // arrange
        var probe = _host.Services.GetRequiredService<ListenerTransportProbe>();
        var before = probe.NotificationNegotiations;
        await using var listener = await _driver.ListenAsync(_owner);
        probe.NotificationNegotiations.Should().Be(before + 1);
        var notifications = _host.Services.GetRequiredService<ICharacterBuildNotifications>();
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();

        // act - capture before the first typed wait
        await notifications.CreatedAsync(_ownerId, firstId);
        await Send(firstId, 1, "pending");
        await listener.EnsureObservationAsync<CharacterChangedNotification>(cancellationToken: testContext.CancellationToken);
        var historical = await listener.EnsureObservationAsync<CharacterCreatedNotification>(
            item => item.CharacterId == firstId, cancellationToken: testContext.CancellationToken);
        var snapshot = listener.Received;

        // assert
        historical.Should().ContainSingle().Which.CharacterId.Should().Be(firstId);
        snapshot.Should().SatisfyRespectively(
            item => item.Should().BeOfType<CharacterCreatedNotification>(),
            item => item.Should().BeOfType<CharacterChangedNotification>());

        // arrange - independent waits share one observation window
        var changes = listener.EnsureObservationAsync<CharacterChangedNotification>(
            item => item.CharacterId == firstId && item.Status == CharacterChangeStatus.Ready,
            count: 2, cancellationToken: testContext.CancellationToken);
        var creations = listener.EnsureObservationAsync<CharacterCreatedNotification>(
            item => item.CharacterId == secondId, count: 2, cancellationToken: testContext.CancellationToken);
        Assert.ThrowsExactly<InvalidOperationException>(listener.ClearInvocations);

        // act
        await Send(firstId, 1, "ready");
        await notifications.CreatedAsync(_ownerId, secondId);
        await Send(secondId, 1, "ready");
        await notifications.CreatedAsync(_ownerId, secondId);
        await Send(firstId, 1, "ready");
        var changed = await changes;
        var created = await creations;
        var replay = await listener.EnsureObservationAsync<CharacterCreatedNotification>(
            item => item.CharacterId == secondId, count: 2, cancellationToken: testContext.CancellationToken);

        // assert
        changed.Should().HaveCount(2).And.OnlyContain(item => item.CharacterId == firstId);
        created.Should().HaveCount(2).And.OnlyContain(item => item.CharacterId == secondId);
        replay.Should().Equal(created);
        listener.GetReceived<CharacterCreatedNotification>().Should().HaveCount(3);
        listener.GetReceived<CharacterChangedNotification>().Should().HaveCount(4);
        snapshot.Should().HaveCount(2);
        listener.ClearInvocations();
        listener.Received.Should().BeEmpty();
        listener.GetReceived<CharacterCreatedNotification>().Should().BeEmpty();
    }

    [TestMethod]
    public async Task Listener_MalformedPayloadFaultsEveryObservedType()
    {
        // arrange
        await using var listener = await _driver.ListenAsync(_owner);
        var created = listener.EnsureObservationAsync<CharacterCreatedNotification>(cancellationToken: testContext.CancellationToken);
        var changed = listener.EnsureObservationAsync<CharacterChangedNotification>(cancellationToken: testContext.CancellationToken);
        var hub = _host.Services.GetRequiredService<IHubContext<CharacterNotificationsHub>>();

        // act
        await hub.Clients.All.SendAsync("CharacterCreated", new { characterId = "invalid" }, _host.CancellationToken);

        // assert
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => created);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => changed);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            listener.EnsureObservationAsync<CharacterChangedNotification>(cancellationToken: testContext.CancellationToken));
        listener.Received.Should().BeEmpty();
    }

    [TestMethod]
    public async Task Listener_RejectsUnsupportedTypesAndAmbiguousSubscriptionsBeforeConnecting()
    {
        // arrange
        var probe = _host.Services.GetRequiredService<ListenerTransportProbe>();
        var before = probe.NotificationNegotiations;

        // act
        var unknown = Assert.ThrowsExactly<ArgumentException>(() => _driver.ListenAsync<object>(_owner));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => _host.ListenAsync(_owner, "/api/characters/notifications",
            SignalREventSubscription.For<CharacterCreatedNotification>("CharacterCreated"),
            SignalREventSubscription.For<CharacterChangedNotification>("charactercreated")));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => _host.ListenAsync(_owner, "/api/characters/notifications",
            SignalREventSubscription.For<CharacterCreatedNotification>("one"),
            SignalREventSubscription.For<CharacterCreatedNotification>("two")));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => _host.ListenAsync(_owner, "/api/characters/notifications"));

        // assert
        unknown.Message.Should().Contain("Unsupported Character notification type");
        probe.NotificationNegotiations.Should().Be(before);
    }

    private async Task<Character?> ReadCreated(Guid characterId)
    {
        await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(_host.CancellationToken);
        return await context.Set<Character>().FindAsync([new CharacterId(characterId)], _host.CancellationToken);
    }

    private static CreateCharacterRequest CreationRequest(string name)
    {
        return new()
        {
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1-f05",
            PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default",
            Name = name
        };
    }

    private async Task RestartHost(Action<IServiceCollection> configure)
    {
        var identityContext = _host.Services.GetRequiredService<IdentityDriverContext>();
        _owner.Dispose();
        await _host.DisposeAsync();
        _host = CreateBuilder(_environment).ConfigureServices(services =>
        {
            services.AddSingleton(identityContext);
            configure(services);
        }).Build();
        _identity = _host.GetDriver<IdentityDriver>();
        _writes = _host.Services.GetRequiredService<BrowserRequestHandler>();
        _driver = _host.GetDriver<CharacterNotificationsDriver>();
        _owner = await _identity.SignIn();
    }

    private Task Send(Guid characterId, long revision, string status)
    {
        return _host.Services.GetRequiredService<ICharacterBuildNotifications>()
            .ChangedAsync(_ownerId, characterId, revision, status);
    }

    private IntegrationHostBuilder CreateBuilder(IntegrationTestEnvironment environment)
    {
        return new IntegrationHostBuilder()
            .RegisterDriverContext<IdentityDriverContext>()
            .WithDriverAssemblies(typeof(IdentityDriver).Assembly, typeof(CharacterNotificationsDriver).Assembly)
            .WithTestContext(testContext, TimeSpan.FromSeconds(60))
            .WithTestEnvironment(environment)
            .WithRealAuthentication()
            .ConfigureServices(services =>
            {
                services.AddSingleton(testContext);
                services.AddSingleton(provider => (IntegrationHost)provider.GetRequiredService<IIntegrationHost>());
                services.AddSingleton<ListenerTransportProbe>();
                services.AddSingleton<IStartupFilter>(provider => provider.GetRequiredService<ListenerTransportProbe>());
                services.RemoveAll<DbContextOptions<IdentityContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityContext>>();
                services.AddDbContext<IdentityContext>(options =>
                    options.UseSqlite($"Data Source={Path.Combine(environment.DataDirectory, "identity.db")};Pooling=False"));
            });
    }
}

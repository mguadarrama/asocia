using Asocia.Core.Email;
using Asocia.Infrastructure.Email;
using MailKit.Net.Smtp;
using Asocia.Tests.Members.UseCases;
using Asocia.Tests.Settings.UseCases;
using Asocia.Tests.Support;

namespace Asocia.Tests.Email.UseCases;

// La cola de emails de Core (OutboxEmailQueue, OutboxProcessor y
// OutboxService) con adaptadores falsos: prioridad, límite diario,
// reintentos, reparto en varios días y cuerpos cifrados. El SMTP real, la
// zona horaria y el despachador los prueban los tests con SQLite.
public sealed class OutboxUseCaseTests
{
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeEmailOutboxRepository _outbox = new();
    private readonly FakeEmailOutboxSettings _settings = new();
    private readonly FakeBodyProtector _protector = new();
    private readonly FakeOutboxNotifier _notifier = new();
    private readonly FakeOutboxMonitor _monitor = new();
    private readonly RecordingTransport _transport = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeAssociationClock _clock;

    public OutboxUseCaseTests()
    {
        _clock = new(DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime));
    }

    private OutboxEmailQueue Queue() => new(_outbox, _unitOfWork, _protector, _notifier, _time);

    private OutboxProcessor Processor() => new(
        _outbox, _unitOfWork, _transport, _settings, _clock, _protector,
        new FakeErrorClassifier(), _monitor, _time);

    private OutboxService Service() => new(
        _outbox, new FakeOutboxQueries(_outbox), Processor(), _unitOfWork, _notifier, _time);

    private Task EnqueueAsync(string to, EmailPriority priority = EmailPriority.Normal, string subject = "Aviso") =>
        Queue().EnqueueAsync(new EmailMessage(to, null, subject, "<p>Hola</p>", "Hola", "notice"), priority);

    // El reloj de la asociación sigue al TimeProvider (zona UTC).
    private void AdvanceDays(int days)
    {
        _time.Advance(TimeSpan.FromDays(days));
        _clock.Today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task Enqueue_SavesPendingWithEncryptedBodiesAndLinksTheMember()
    {
        _outbox.MemberIdsByAddress["socia@example.test"] = 7;

        await Queue().EnqueueAsync(
            new EmailMessage(" Socia@Example.test ", "Socia", "Asunto", "<p>Hola</p>", "Hola", "auth"),
            EmailPriority.High);

        var row = Assert.Single(_outbox.Messages);
        Assert.Equal(" Socia@Example.test ", row.ToAddress);
        Assert.Equal(7, row.MemberId);
        Assert.Equal(OutboxStatus.Pending, row.Status);
        Assert.Equal(EmailPriority.High, row.Priority);
        Assert.Equal(FakeBodyProtector.Prefix + "<p>Hola</p>", row.HtmlBody);
        Assert.Equal(FakeBodyProtector.Prefix + "Hola", row.TextBody);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, row.NotBeforeUtc);
        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.Equal(1, _notifier.Notifications);
    }

    [Fact]
    public async Task Process_SendsHighBeforeNormalAndBulk_InOrderOfArrival()
    {
        await EnqueueAsync("masivo@example.test", EmailPriority.Bulk);
        _time.Advance(TimeSpan.FromSeconds(1));
        await EnqueueAsync("normal@example.test", EmailPriority.Normal);
        _time.Advance(TimeSpan.FromSeconds(1));
        await EnqueueAsync("enlace@example.test", EmailPriority.High);

        var sent = await Processor().ProcessOnceAsync();

        Assert.Equal(3, sent);
        Assert.Equal(
            ["enlace@example.test", "normal@example.test", "masivo@example.test"],
            _transport.Sent.Select(m => m.ToAddress));
        Assert.Equal("<p>Hola</p>", _transport.Sent[0].HtmlBody);
        Assert.All(_outbox.Messages, m => Assert.Equal(OutboxStatus.Sent, m.Status));
    }

    [Fact]
    public async Task Process_HighEnqueuedMidPass_GoesInTheNextBatch()
    {
        for (var i = 0; i < 15; i++)
        {
            await EnqueueAsync($"masivo{i}@example.test", EmailPriority.Bulk);
        }

        var added = false;
        _transport.OnSend = () =>
        {
            if (!added)
            {
                added = true;
                EnqueueAsync("urgente@example.test", EmailPriority.High).GetAwaiter().GetResult();
            }
        };

        await Processor().ProcessOnceAsync();

        Assert.Equal(16, _transport.Sent.Count);
        Assert.Equal("urgente@example.test", _transport.Sent[10].ToAddress);
    }

    [Fact]
    public async Task Process_DailyLimit_SpreadsTheQueueOverSeveralDays()
    {
        _settings.DailyLimit = 2;
        for (var i = 0; i < 5; i++)
        {
            await EnqueueAsync($"socia{i}@example.test");
        }

        Assert.Equal(2, await Processor().ProcessOnceAsync());
        Assert.Equal(0, await Processor().ProcessOnceAsync());
        Assert.Contains("limit:2", _monitor.Events);

        AdvanceDays(1);
        Assert.Equal(2, await Processor().ProcessOnceAsync());

        AdvanceDays(1);
        Assert.Equal(1, await Processor().ProcessOnceAsync());
        Assert.All(_outbox.Messages, m => Assert.Equal(OutboxStatus.Sent, m.Status));
    }

    [Fact]
    public async Task Process_WithoutSmtp_SendsNothing()
    {
        _settings.IsConfigured = false;
        await EnqueueAsync("socia@example.test");

        Assert.Equal(0, await Processor().ProcessOnceAsync());
        Assert.Equal(OutboxStatus.Pending, Assert.Single(_outbox.Messages).Status);
        Assert.Empty(_transport.Sent);
    }

    [Fact]
    public async Task Process_Failure_RetriesWithGrowingDelaysAndThenFails()
    {
        _settings.MaxAttempts = 3;
        _transport.Failure = new TimeoutException("sin respuesta de socia@example.test");
        await EnqueueAsync("socia@example.test");
        var row = Assert.Single(_outbox.Messages);

        Assert.Equal(0, await Processor().ProcessOnceAsync());
        Assert.Equal(1, row.Attempts);
        Assert.Equal(OutboxStatus.Pending, row.Status);
        Assert.Equal(OutboxErrorCodes.Timeout, row.LastError);
        Assert.Equal(_time.GetUtcNow().UtcDateTime + TimeSpan.FromMinutes(1), row.NotBeforeUtc);

        // Antes de la espera no se vuelve a intentar.
        await Processor().ProcessOnceAsync();
        Assert.Equal(1, row.Attempts);

        _time.Advance(TimeSpan.FromMinutes(1));
        await Processor().ProcessOnceAsync();
        Assert.Equal(2, row.Attempts);
        Assert.Equal(_time.GetUtcNow().UtcDateTime + TimeSpan.FromMinutes(5), row.NotBeforeUtc);

        _time.Advance(TimeSpan.FromMinutes(5));
        await Processor().ProcessOnceAsync();
        Assert.Equal(3, row.Attempts);
        Assert.Equal(OutboxStatus.Failed, row.Status);
        Assert.Equal($"failed:{row.Id}:3:{OutboxErrorCodes.Timeout}", _monitor.Events[^1]);
        Assert.DoesNotContain(_monitor.Events, e => e.Contains("socia@", StringComparison.Ordinal));
    }

    // Sin bucle infinito: los mensajes que fallan pasan a NotBeforeUtc
    // futuro y no vuelven a salir en la misma pasada.
    [Fact]
    public async Task Process_FailingMessages_AreNotRetriedWithinSamePass()
    {
        var calls = 0;
        _transport.OnSend = () => calls++;
        _transport.Failure = new InvalidOperationException("fallo simulado del SMTP");
        await EnqueueAsync("socia1@example.test", subject: "Aviso 1");
        await EnqueueAsync("socia2@example.test", subject: "Aviso 2");

        Assert.Equal(0, await Processor().ProcessOnceAsync());

        Assert.Equal(2, calls);
        Assert.All(_outbox.Messages, row =>
        {
            Assert.Equal(OutboxStatus.Pending, row.Status);
            Assert.Equal(1, row.Attempts);
            Assert.Equal(OutboxErrorCodes.Unknown, row.LastError);
        });
    }

    // Con el clasificador real (OutboxErrorClassifier), el fallo del SMTP se
    // guarda como código estable, nunca con el texto del servidor (que puede
    // llevar la dirección del destinatario).
    [Theory]
    [InlineData("auth")]
    [InlineData("rejected")]
    [InlineData("timeout")]
    public async Task Process_SendFailure_StoresAStableCode_WithoutTheAddress(string kind)
    {
        const string address = "socia-fallo@example.test";
        _transport.Failure = kind switch
        {
            "auth" => new MailKit.Security.AuthenticationException(
                $"Credenciales rechazadas para {address}"),
            "rejected" => new SmtpCommandException(
                SmtpErrorCode.RecipientNotAccepted,
                SmtpStatusCode.MailboxUnavailable,
                $"Destinatario desconocido: {address}"),
            _ => new TimeoutException($"Tiempo agotado conectando para {address}"),
        };
        var expected = kind switch
        {
            "auth" => OutboxErrorCodes.AuthFailed,
            "rejected" => OutboxErrorCodes.Rejected,
            _ => OutboxErrorCodes.Timeout,
        };
        _settings.MaxAttempts = 1;
        await EnqueueAsync(address);
        var processor = new OutboxProcessor(
            _outbox, _unitOfWork, _transport, _settings, _clock, _protector,
            new OutboxErrorClassifier(), _monitor, _time);

        await processor.ProcessOnceAsync();

        var row = Assert.Single(_outbox.Messages);
        Assert.Equal(OutboxStatus.Failed, row.Status);
        Assert.Equal(expected, row.LastError);
        Assert.DoesNotContain(address, row.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Process_UnreadableBody_FailsWithoutRetries()
    {
        _outbox.Add(new OutboxMessage
        {
            ToAddress = "socia@example.test",
            Subject = "Aviso",
            HtmlBody = "en claro",
            TextBody = "en claro",
            Status = OutboxStatus.Pending,
            NotBeforeUtc = _time.GetUtcNow().UtcDateTime,
        });

        Assert.Equal(0, await Processor().ProcessOnceAsync());

        var row = Assert.Single(_outbox.Messages);
        Assert.Equal(OutboxStatus.Failed, row.Status);
        Assert.Equal(_settings.MaxAttempts, row.Attempts);
        Assert.Equal(OutboxErrorCodes.BodyUnreadable, row.LastError);
        Assert.Empty(_transport.Sent);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(3, 30)]
    [InlineData(4, 120)]
    [InlineData(9, 120)]
    public void DelayForAttempt_FollowsTheTable(int attempts, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), OutboxProcessor.DelayForAttempt(attempts));

    [Fact]
    public async Task Stats_CountTodayInTheAssociationDay()
    {
        _settings.DailyLimit = 300;
        await EnqueueAsync("ayer@example.test");
        await Processor().ProcessOnceAsync();
        AdvanceDays(1);
        await EnqueueAsync("hoy@example.test");
        await Processor().ProcessOnceAsync();
        await EnqueueAsync("pendiente@example.test");
        _outbox.Messages[^1].NotBeforeUtc = _time.GetUtcNow().UtcDateTime.AddHours(1);

        var stats = await Service().GetStatsAsync();

        Assert.Equal(new OutboxStats(Pending: 1, SentToday: 1, Failed: 0, DailyLimit: 300), stats);
    }

    [Fact]
    public async Task RetryFailed_ReturnsThemToPendingAndWakesTheDispatcher()
    {
        _settings.MaxAttempts = 1;
        _transport.Failure = new InvalidOperationException();
        await EnqueueAsync("socia@example.test");
        await Processor().ProcessOnceAsync();
        var notificationsBefore = _notifier.Notifications;

        var retried = await Service().RetryFailedAsync();

        Assert.Equal(1, retried);
        var row = Assert.Single(_outbox.Messages);
        Assert.Equal(OutboxStatus.Pending, row.Status);
        Assert.Equal(0, row.Attempts);
        Assert.Null(row.LastError);
        Assert.Equal(_time.GetUtcNow().UtcDateTime, row.NotBeforeUtc);
        Assert.Equal(notificationsBefore + 1, _notifier.Notifications);

        Assert.Equal(0, await Service().RetryFailedAsync());
        Assert.Equal(notificationsBefore + 1, _notifier.Notifications);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(-5, 100)]
    [InlineData(20, 20)]
    [InlineData(5000, 1000)]
    public async Task ListFailed_BoundsTheTake(int take, int expected)
    {
        var queries = new FakeOutboxQueries(_outbox);
        var service = new OutboxService(_outbox, queries, Processor(), _unitOfWork, _notifier, _time);

        await service.ListFailedAsync(take);

        Assert.Equal(expected, queries.LastTake);
    }
}

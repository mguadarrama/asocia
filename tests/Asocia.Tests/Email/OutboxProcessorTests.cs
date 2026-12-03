using System.Net;
using Asocia.Core.Email;
using Asocia.Infrastructure.Email;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using MailKit.Net.Smtp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Asocia.Tests.Email;

public sealed class OutboxProcessorTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();


    // Criterio 1: un email encolado se envia y queda Sent con SentAtUtc.
    [Fact]
    public async Task EnqueuedEmail_IsSent_WithSentAtUtc()
    {
        using var factory = EmailTestSetup.Create(_data, EmailTestSetup.Smtp());
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            await queue.EnqueueAsync(
                new EmailMessage("socia1@example.org", "Marta Puig Soler", "Convocatoria", "<p>Hola</p>", "Hola", "notice"),
                EmailPriority.Normal);
        }

        int sent;
        using (var scope = factory.Services.CreateScope())
        {
            sent = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
        }

        Assert.Equal(1, sent);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var row = await db.OutboxMessages.SingleAsync();
            Assert.Equal(OutboxStatus.Sent, row.Status);
            Assert.NotNull(row.SentAtUtc);

            var transport = (FakeEmailTransport)scope.ServiceProvider.GetRequiredService<IEmailTransport>();
            var delivered = Assert.Single(transport.Sent);
            Assert.Equal("socia1@example.org", delivered.ToAddress);
            Assert.Equal("Convocatoria", delivered.Subject);
            Assert.Equal("notice", delivered.Category);
        }
    }

    // Criterio 2: con DailyLimit = 3 y 5 encolados, hoy se envian 3; al
    // avanzar el reloj al dia siguiente, se envian los otros 2.
    [Fact]
    public async Task DailyLimit_SendsThreeToday_AndTwoTomorrow()
    {
        using var factory = EmailTestSetup.Create(_data, EmailTestSetup.Smtp(dailyLimit: "3"));
        factory.CreateClient();
        var time = (FakeTimeProvider)factory.Services.GetRequiredService<TimeProvider>();

        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            for (var i = 0; i < 5; i++)
            {
                await queue.EnqueueAsync(
                    new EmailMessage($"socia{i}@example.org", null, $"Aviso {i}", "<p>Hola</p>", "Hola", "notice"),
                    EmailPriority.Normal);
            }
        }

        int first;
        using (var scope = factory.Services.CreateScope())
        {
            first = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
        }

        Assert.Equal(3, first);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(3, await db.OutboxMessages.CountAsync(m => m.Status == OutboxStatus.Sent));
            Assert.Equal(2, await db.OutboxMessages.CountAsync(m => m.Status == OutboxStatus.Pending));
        }

        time.Advance(TimeSpan.FromDays(1));

        int second;
        using (var scope = factory.Services.CreateScope())
        {
            second = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
        }

        Assert.Equal(2, second);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(5, await db.OutboxMessages.CountAsync(m => m.Status == OutboxStatus.Sent));
            var transport = (FakeEmailTransport)scope.ServiceProvider.GetRequiredService<IEmailTransport>();
            Assert.Equal(5, transport.Sent.Count);
        }
    }

    // Criterio 3: con 10 Bulk en cola y un High encolado despues, el High
    // sale primero.
    [Fact]
    public async Task HighPriority_JumpsAheadOfBulk()
    {
        using var factory = EmailTestSetup.Create(_data, EmailTestSetup.Smtp());
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            for (var i = 0; i < 10; i++)
            {
                await queue.EnqueueAsync(
                    new EmailMessage($"masivo{i}@example.org", null, $"Masivo {i}", "<p>Hola</p>", "Hola", "bulk"),
                    EmailPriority.Bulk);
            }

            await queue.EnqueueAsync(
                new EmailMessage("urgente@example.org", null, "Enlace magico", "<p>Hola</p>", "Hola", "auth"),
                EmailPriority.High);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var sent = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
            Assert.Equal(11, sent);

            var transport = (FakeEmailTransport)scope.ServiceProvider.GetRequiredService<IEmailTransport>();
            Assert.Equal(11, transport.Sent.Count);
            Assert.Equal("Enlace magico", transport.Sent[0].Subject);
        }
    }

    private sealed class FailingEmailTransport : IEmailTransport
    {
        public int Calls;

        public Task SendAsync(EmailMessage message, CancellationToken ct = default)
        {
            Calls++;
            throw new InvalidOperationException("fallo simulado del SMTP");
        }
    }

    private sealed class ErrorEmailTransport(Exception error) : IEmailTransport
    {
        public Task SendAsync(EmailMessage message, CancellationToken ct = default) =>
            Task.FromException(error);
    }

    // Recoge los mensajes ya formateados (y la excepcion, si la hay) para
    // poder comprobar que no aparece ningun email.
    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_messages)
                {
                    return _messages.ToList();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(List<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                lock (messages)
                {
                    messages.Add(formatter(state, exception));
                    if (exception is not null)
                    {
                        messages.Add(exception.ToString());
                    }
                }
            }
        }
    }

    private sealed class CallbackEmailTransport(Action onFirstSend) : IEmailTransport
    {
        private bool _fired;

        public readonly List<EmailMessage> Sent = [];

        public Task SendAsync(EmailMessage message, CancellationToken ct = default)
        {
            if (!_fired)
            {
                _fired = true;
                onFirstSend();
            }

            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    // Criterio 4: si el transporte falla, espera exponencial y tras
    // MaxAttempts el mensaje queda Failed.
    [Fact]
    public async Task FailingTransport_RetriesWithBackoff_ThenFails()
    {
        var failing = new FailingEmailTransport();
        using var factory = EmailTestSetup.Create(
            _data,
            EmailTestSetup.Smtp(maxAttempts: "5"),
            configure: services => services.AddSingleton<IEmailTransport>(failing));
        factory.CreateClient();
        var time = (FakeTimeProvider)factory.Services.GetRequiredService<TimeProvider>();

        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            await queue.EnqueueAsync(
                new EmailMessage("socia1@example.org", null, "Aviso", "<p>Hola</p>", "Hola", "notice"),
                EmailPriority.Normal);
        }

        // Esperas: 1, 5, 30 y 120 minutos; al quinto intento, Failed.
        var expectedDelays = new[] { 1, 5, 30, 120 };
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            using (var scope = factory.Services.CreateScope())
            {
                var sent = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
                Assert.Equal(0, sent);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
                var row = await db.OutboxMessages.SingleAsync();
                Assert.Equal(OutboxStatus.Pending, row.Status);
                Assert.Equal(attempt, row.Attempts);
                Assert.Equal(OutboxErrorCodes.Unknown, row.LastError);
            }

            time.Advance(TimeSpan.FromMinutes(expectedDelays[attempt - 1]));
        }

        using (var scope = factory.Services.CreateScope())
        {
            var sent = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
            Assert.Equal(0, sent);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var row = await db.OutboxMessages.SingleAsync();
            Assert.Equal(OutboxStatus.Failed, row.Status);
            Assert.Equal(5, row.Attempts);
        }

        Assert.Equal(5, failing.Calls);
    }

    // El fallo del SMTP se guarda como codigo estable, nunca con el texto del
    // servidor (que puede llevar la direccion del destinatario).
    [Theory]
    [InlineData("auth")]
    [InlineData("rejected")]
    [InlineData("timeout")]
    public async Task SendFailure_StoresAStableCode_WithoutTheAddress(string kind)
    {
        const string address = "socia-fallo@example.org";
        Exception error = kind switch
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

        using var factory = EmailTestSetup.Create(
            _data,
            EmailTestSetup.Smtp(maxAttempts: "1"),
            configure: services =>
                services.AddSingleton<IEmailTransport>(new ErrorEmailTransport(error)));
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            await queue.EnqueueAsync(
                new EmailMessage(address, null, "Aviso", "<p>Hola</p>", "Hola", "notice"),
                EmailPriority.Normal);
        }

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var row = await db.OutboxMessages.SingleAsync();
            Assert.Equal(OutboxStatus.Failed, row.Status);
            Assert.Equal(expected, row.LastError);
            Assert.DoesNotContain(address, row.LastError, StringComparison.Ordinal);
        }
    }

    // El log identifica el mensaje por OutboxId: ni la direccion ni el texto
    // de la excepcion del transporte llegan al log.
    [Fact]
    public async Task SendFailure_LogsTheOutboxId_AndNeverTheAddress()
    {
        const string address = "privada@example.org";
        var capture = new CapturingLoggerProvider();
        var error = new InvalidOperationException($"No se pudo entregar a {address}");

        using var factory = EmailTestSetup.Create(
            _data,
            EmailTestSetup.Smtp(maxAttempts: "1"),
            configure: services =>
                services.AddSingleton<IEmailTransport>(new ErrorEmailTransport(error)),
            configureLogging: logging => logging.AddProvider(capture));
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            await queue.EnqueueAsync(
                new EmailMessage(address, null, "Aviso", "<p>Hola</p>", "Hola", "notice"),
                EmailPriority.Normal);
        }

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
        }

        int id;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            id = (await db.OutboxMessages.SingleAsync()).Id;
        }

        var logs = string.Join("\n", capture.Messages);
        Assert.DoesNotContain(address, logs, StringComparison.Ordinal);
        Assert.Contains($"Email {id}", logs, StringComparison.Ordinal);
    }

    // Prioridad en pasadas largas: con 30 Bulk en cola, un High encolado
    // durante el primer envio tiene que salir en el lote siguiente, antes
    // que el Bulk numero 12.
    [Fact]
    public async Task HighEnqueuedMidPass_JumpsAheadOfRemainingBulk()
    {
        WebApplicationFactory<Program>? holder = null;
        var transport = new CallbackEmailTransport(() =>
        {
            using var scope = holder!.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var protector = scope.ServiceProvider
                .GetRequiredService<IDataProtectionProvider>()
                .CreateProtector(EmailBodyProtection.Purpose);
            var now = ((FakeTimeProvider)holder.Services.GetRequiredService<TimeProvider>())
                .GetUtcNow().UtcDateTime;
            db.OutboxMessages.Add(
                new OutboxMessage
                {
                    ToAddress = "urgente@example.org",
                    Subject = "Enlace urgente",
                    HtmlBody = protector.Protect("<p>Hola</p>"),
                    TextBody = protector.Protect("Hola"),
                    Priority = EmailPriority.High,
                    Status = OutboxStatus.Pending,
                    NotBeforeUtc = now,
                    CreatedAtUtc = now,
                    Category = "auth",
                });
            db.SaveChanges();
        });

        using var factory = EmailTestSetup.Create(
            _data,
            EmailTestSetup.Smtp(),
            configure: services => services.AddSingleton<IEmailTransport>(transport));
        holder = factory;
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            for (var i = 0; i < 30; i++)
            {
                await queue.EnqueueAsync(
                    new EmailMessage($"masivo{i}@example.org", null, $"Bulk {i}", "<p>Hola</p>", "Hola", "bulk"),
                    EmailPriority.Bulk);
            }
        }

        int sent;
        using (var scope = factory.Services.CreateScope())
        {
            sent = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
        }

        Assert.Equal(31, sent);
        var subjects = transport.Sent.Select(m => m.Subject).ToList();
        var high = subjects.IndexOf("Enlace urgente");
        var bulk12 = subjects.IndexOf("Bulk 12");
        Assert.True(high >= 0 && bulk12 >= 0);
        Assert.True(high < bulk12, $"High en posicion {high}, Bulk 12 en posicion {bulk12}");
    }

    // Sin bucle infinito: los mensajes que fallan pasan a NotBeforeUtc
    // futuro y no vuelven a salir en la misma pasada.
    [Fact]
    public async Task FailingMessages_AreNotRetriedWithinSamePass()
    {
        var failing = new FailingEmailTransport();
        using var factory = EmailTestSetup.Create(
            _data,
            EmailTestSetup.Smtp(),
            configure: services => services.AddSingleton<IEmailTransport>(failing));
        factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            await queue.EnqueueAsync(
                new EmailMessage("socia1@example.org", null, "Aviso 1", "<p>Hola</p>", "Hola", "notice"),
                EmailPriority.Normal);
            await queue.EnqueueAsync(
                new EmailMessage("socia2@example.org", null, "Aviso 2", "<p>Hola</p>", "Hola", "notice"),
                EmailPriority.Normal);
        }

        int sent;
        using (var scope = factory.Services.CreateScope())
        {
            sent = await scope.ServiceProvider.GetRequiredService<OutboxProcessor>().ProcessOnceAsync();
        }

        Assert.Equal(0, sent);
        Assert.Equal(2, failing.Calls);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var rows = await db.OutboxMessages.OrderBy(m => m.Id).ToListAsync();
            Assert.All(rows, row =>
            {
                Assert.Equal(OutboxStatus.Pending, row.Status);
                Assert.Equal(1, row.Attempts);
            });
        }
    }

    // Criterio 6: sin configuracion SMTP la app arranca y los emails se
    // quedan como Pending (el dispatcher real sigue activo en este test).
    [Fact]
    public async Task WithoutSmtpConfig_AppStarts_AndEmailsStayPending()
    {
        using var factory = EmailTestSetup.Create(
            _data,
            new Dictionary<string, string?> { ["Email:PollSeconds"] = "1" },
            removeDispatcher: false);
        var client = factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            await queue.EnqueueAsync(
                new EmailMessage("socia1@example.org", null, "Aviso", "<p>Hola</p>", "Hola", "notice"),
                EmailPriority.Normal);
        }

        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await Task.Delay(TimeSpan.FromSeconds(2.5));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var row = await db.OutboxMessages.SingleAsync();
            Assert.Equal(OutboxStatus.Pending, row.Status);
            Assert.Null(row.SentAtUtc);

            var transport = (FakeEmailTransport)scope.ServiceProvider.GetRequiredService<IEmailTransport>();
            Assert.Empty(transport.Sent);
        }
    }
}

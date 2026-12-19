namespace Asocia.Core.Email;

// Puerto de salida de la cola de emails (outbox). Lo implementa
// EfEmailOutboxRepository sobre el AsociaDbContext del scope: lo que se
// añade o se modifica se guarda con IUnitOfWork. Los mensajes se devuelven
// con seguimiento.
public interface IEmailOutboxRepository
{
    // Id del socio cuya dirección (ya normalizada) es esa, o null. El email
    // del socio es único. Solo lee: no deja la ficha en seguimiento.
    Task<int?> FindMemberIdByAddressAsync(string normalizedAddress, CancellationToken ct = default);

    // Pendientes cuyo NotBeforeUtc ya ha llegado, por prioridad (High
    // primero), después por CreatedAtUtc y por id, como mucho take.
    Task<IReadOnlyList<OutboxMessage>> ListDueAsync(DateTime nowUtc, int take, CancellationToken ct = default);

    // Enviados con SentAtUtc dentro de [fromUtc, toUtc).
    Task<int> CountSentBetweenAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct = default);

    Task<int> CountByStatusAsync(OutboxStatus status, CancellationToken ct = default);

    // Todos los fallidos, para volver a encolarlos.
    Task<IReadOnlyList<OutboxMessage>> ListFailedAsync(CancellationToken ct = default);

    void Add(OutboxMessage message);
}

// Puerto de lectura de la pantalla de estado: los fallidos sin cuerpo. Lo
// implementa OutboxQueryService con EF.
public interface IOutboxQueryService
{
    // Fallidos, del más reciente al más antiguo, como mucho take filas (ya
    // acotado por quien llama).
    Task<IReadOnlyList<FailedOutboxMessage>> ListFailedAsync(int take, CancellationToken ct = default);
}

// Ajustes de envío que necesita la cola (sección «Email» de la
// configuración). Los lee de las opciones un adaptador de Infrastructure.
public interface IEmailOutboxSettings
{
    // Hay servidor SMTP y remitente: sin ellos no se envía nada y los
    // emails se quedan en Pending.
    bool IsConfigured { get; }

    // Máximo de envíos por día natural de la asociación; 0 = sin límite.
    int DailyLimit { get; }

    // Intentos antes de dar un email por fallido.
    int MaxAttempts { get; }
}

// Cifrado de los cuerpos guardados en la cola, para que un enlace mágico en
// la base de datos no sirva sin las claves. Lo implementa
// DataProtectionEmailBodyProtector.
public interface IEmailBodyProtector
{
    string Protect(string plainText);

    // Falso si el texto no se puede descifrar con estas claves.
    bool TryUnprotect(string protectedText, out string plainText);
}

// Despierta al despachador en segundo plano para que no espere a la
// siguiente pasada. Lo implementa OutboxSignal.
public interface IOutboxNotifier
{
    void Notify();
}

// Convierte un fallo del transporte en un código estable (OutboxErrorCodes).
// El texto de la excepción puede llevar la dirección del destinatario, así
// que nunca se guarda. Lo implementa OutboxErrorClassifier (MailKit).
public interface IEmailSendErrorClassifier
{
    string Classify(Exception exception);
}

// Lo que la cola anota en el log. Solo ids y códigos: nunca el
// destinatario, el asunto ni el cuerpo.
public interface IEmailOutboxMonitor
{
    void DailyLimitReached(int dailyLimit);

    void BodyUnreadable(int outboxId);

    void GaveUp(int outboxId, int attempts, string errorCode);

    void WillRetry(int outboxId, int attempts, string errorCode, DateTime notBeforeUtc);
}

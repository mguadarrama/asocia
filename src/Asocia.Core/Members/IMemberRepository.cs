namespace Asocia.Core.Members;

// Puerto de salida del agregado Member: la ficha, su historial, sus roles y
// sus alias de pagador. Lo implementa EfMemberRepository sobre el
// AsociaDbContext del scope, así que lo que carga y marca se guarda con
// IUnitOfWork junto con lo de los demás repositorios.
//
// Los métodos «Find…» devuelven entidades con seguimiento (se modifican y se
// guardan con IUnitOfWork); los «…Untracked» son solo para leer.
public interface IMemberRepository
{
    // Ficha con seguimiento, sea socio o cuenta técnica, activa o de baja.
    Task<Member?> FindAsync(int memberId, CancellationToken ct = default);

    // Ficha con seguimiento por su email ya normalizado (minúsculas y sin
    // espacios), sea socio o cuenta técnica, activa o de baja.
    Task<Member?> FindByEmailAsync(string normalizedEmail, CancellationToken ct = default);

    // La misma ficha sin seguimiento, para leer sus valores.
    Task<Member?> FindUntrackedAsync(int memberId, CancellationToken ct = default);

    // Ficha con sus roles cargados y con seguimiento.
    Task<Member?> FindWithRolesAsync(int memberId, CancellationToken ct = default);

    // La misma ficha con sus roles, sin seguimiento.
    Task<Member?> FindWithRolesUntrackedAsync(int memberId, CancellationToken ct = default);

    // Socio activo (sin fecha de baja) con sus roles cargados y con
    // seguimiento, o null si no existe o ya es baja.
    Task<Member?> FindActiveMemberWithRolesAsync(int memberId, CancellationToken ct = default);

    // Socio real (no cuenta técnica) con seguimiento, activo o de baja.
    Task<Member?> FindRealMemberAsync(int memberId, CancellationToken ct = default);

    // Cierto si existe y es un socio real (no una cuenta técnica).
    Task<bool> IsRealMemberAsync(int memberId, CancellationToken ct = default);

    // Socios reales activos con email que no han entrado nunca, con
    // seguimiento y por número de socio.
    Task<IReadOnlyList<Member>> ListActiveNeverLoggedInWithEmailAsync(CancellationToken ct = default);

    // Ids de los socios reales de alta en esa fecha: alta anterior o igual
    // y sin baja o con baja posterior (generación de cuotas por periodo).
    Task<IReadOnlyList<int>> ListRealMemberIdsActiveOnAsync(DateOnly date, CancellationToken ct = default);

    // Socios reales (activos o de baja) con cuota mensual asignada, con
    // seguimiento.
    Task<IReadOnlyList<Member>> ListRealMembersWithRecurringFeeAsync(CancellationToken ct = default);

    // Socios reales activos sin cuota mensual asignada, con seguimiento.
    Task<IReadOnlyList<Member>> ListActiveRealMembersWithoutRecurringFeeAsync(CancellationToken ct = default);

    // Unicidad del email entre todas las fichas (socios y cuentas técnicas),
    // sin contar exceptMemberId.
    Task<bool> EmailExistsAsync(string email, int? exceptMemberId = null, CancellationToken ct = default);

    // Unicidad del número de socio, sin contar exceptMemberId.
    Task<bool> MemberNumberExistsAsync(int memberNumber, int? exceptMemberId = null, CancellationToken ct = default);

    // Números de socio ya usados (para la importación).
    Task<IReadOnlySet<int>> ListMemberNumbersAsync(CancellationToken ct = default);

    // Emails de todas las fichas, ya normalizados.
    Task<IReadOnlySet<string>> ListEmailsAsync(CancellationToken ct = default);

    // Emails de las cuentas técnicas.
    Task<IReadOnlySet<string>> ListSystemAccountEmailsAsync(CancellationToken ct = default);

    void Add(Member member);

    // Entrada del historial del socio. Se guarda con IUnitOfWork.
    void AddHistoryEntry(MemberHistoryEntry entry);

    // Cierto si el socio tiene algún rol.
    Task<bool> HasRolesAsync(int memberId, CancellationToken ct = default);

    // Roles del socio, con seguimiento.
    Task<IReadOnlyList<MemberRole>> ListRolesAsync(int memberId, CancellationToken ct = default);

    // Marca los roles para borrarlos con el siguiente guardado.
    void RemoveRoles(IEnumerable<MemberRole> roles);

    // Da por usados los enlaces mágicos pendientes del socio. Se ejecuta en
    // el momento (no espera al guardado), dentro de la transacción abierta
    // si la hay.
    Task RevokePendingMagicLinksAsync(int memberId, DateTime usedAtUtc, CancellationToken ct = default);

    // Borra los alias de pagador del socio. Se ejecuta en el momento.
    Task DeletePayerAliasesAsync(int memberId, CancellationToken ct = default);

    // Cierto si el socio ya tiene guardado ese alias de pagador. El texto
    // ya va normalizado (PayerTextNormalizer.AliasText) y el índice único
    // es (MemberId, Text).
    Task<bool> PayerAliasExistsAsync(int memberId, string text, CancellationToken ct = default);

    // El alias del socio con ese texto, con seguimiento, o null.
    Task<MemberPayerAlias?> FindPayerAliasAsync(int memberId, string text, CancellationToken ct = default);

    // Añade un alias de pagador. Se guarda con IUnitOfWork.
    void AddPayerAlias(MemberPayerAlias alias);

    // Marca un alias de pagador para borrarlo con el siguiente guardado.
    void RemovePayerAlias(MemberPayerAlias alias);

    // Cierto si la ficha tiene dinero encima: cuotas, pagos (suyos o
    // apuntados por ella), apuntes de caja creados por ella o capital social.
    Task<bool> HasMemberDataAsync(int memberId, CancellationToken ct = default);

    // HasMemberDataAsync más el rastro de auditoría: importaciones del
    // banco, revisiones de movimientos, reglas de clasificación, capital
    // apuntado a otros y entradas de historial hechas por ella.
    Task<bool> HasLinkedDataAsync(int memberId, CancellationToken ct = default);

    // Borra una ficha sin datos contables con sus hijos propios (alias,
    // roles, enlaces mágicos e historial). Los hijos se borran en el
    // momento; la ficha, con el siguiente guardado.
    Task RemoveWithOwnedRowsAsync(Member member, CancellationToken ct = default);
}

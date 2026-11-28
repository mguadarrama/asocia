using Microsoft.Playwright;

namespace Asocia.E2E.Support;

public static class Login
{
    // Autentica la pagina como el socio indicado. Hay que llamarlo antes
    // de navegar, para que la cabecera llegue en la primera peticion.
    public static Task LoginAsAsync(IPage page, int memberId) =>
        page.SetExtraHTTPHeadersAsync(new Dictionary<string, string>
        {
            [TestAuth.MemberHeader] = memberId.ToString(),
        });
}

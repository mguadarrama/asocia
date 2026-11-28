// Fechas dd/mm/aaaa en los campos de la web.
//
// Es una ayuda opcional: sin JavaScript el campo sigue siendo un input de
// texto normal y el servidor entiende igualmente 5/3/2026 o 05/03/2026. Aqui
// solo se van poniendo las barras mientras se escribe, sin librerias ni
// estilos en linea (compatible con una CSP que prohíba el script inline).
(function () {
  "use strict";

  var MAX_DIGITS = 8;

  function format(value) {
    var digits = value.replace(/\D/g, "").slice(0, MAX_DIGITS);
    var result = "";
    for (var i = 0; i < digits.length; i++) {
      if (i === 2 || i === 4) {
        result += "/";
      }
      result += digits.charAt(i);
    }

    // Si la persona acaba de escribir la barra, se respeta.
    if ((digits.length === 2 || digits.length === 4) && /\/$/.test(value)) {
      result += "/";
    }

    return result;
  }

  function onInput(event) {
    var input = event.target;
    if (!input || !input.classList || !input.classList.contains("date-input")) {
      return;
    }

    var masked = format(input.value);
    if (masked === input.value) {
      return;
    }

    input.value = masked;
    input.setSelectionRange(masked.length, masked.length);
  }

  document.addEventListener("input", onInput);
})();

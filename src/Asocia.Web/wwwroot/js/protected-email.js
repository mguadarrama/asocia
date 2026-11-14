// Monta los enlaces de email protegidos del aviso de privacidad. El HTML solo
// lleva el usuario y el dominio al revés en data-u y data-d, para que los
// robots que recogen direcciones no encuentren ningún email. Sin JavaScript
// se queda el texto «usuario [arroba] dominio [punto] com».
(function () {
  "use strict";
  function reverse(value) {
    return value.split("").reverse().join("");
  }
  document.querySelectorAll(".protected-email[data-u][data-d]").forEach(function (span) {
    var email = reverse(span.getAttribute("data-u")) + "@" + reverse(span.getAttribute("data-d"));
    var link = document.createElement("a");
    link.href = "mailto:" + email;
    link.textContent = email;
    span.textContent = "";
    span.appendChild(link);
  });
})();

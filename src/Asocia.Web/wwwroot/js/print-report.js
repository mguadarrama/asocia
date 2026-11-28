// «Imprimir / PDF» del estado de cuentas.
//
// La impresion la resuelve el navegador (window.print): el CSS de impresion
// de site.css oculta la cabecera, el menu y los filtros, y abre el detalle
// de cada mes. El boton se enlaza desde aqui para que la CSP no necesite
// permitir scripts en linea.
(function () {
  "use strict";

  function bind() {
    var button = document.getElementById("print-report");
    if (!button) {
      return;
    }

    button.addEventListener("click", function () {
      window.print();
    });
  }

  if (document.readyState === "loading") {
    document.addEventListener("DOMContentLoaded", bind);
  } else {
    bind();
  }
})();

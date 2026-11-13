// En escritorio, abrir un desplegable del menu cierra los demas. Sin
// JavaScript los grupos siguen funcionando con <details> y <summary>.
(function () {
  "use strict";

  var desktop = window.matchMedia("(min-width: 48rem)");
  var groups = document.querySelectorAll("[data-nav-group]");

  groups.forEach(function (group) {
    group.addEventListener("toggle", function () {
      if (!desktop.matches || !group.open) {
        return;
      }

      groups.forEach(function (other) {
        if (other !== group) {
          other.open = false;
        }
      });
    });
  });
})();

/* Aplica tema, paleta e densidade antes de a página ser desenhada. Carregado de forma bloqueante pelo
   index.html. Precisa ficar em sincronia com src/features/preferences/appearance.ts, que faz o
   mesmo depois que o app sobe (e reage quando a preferência muda). */
(function () {
  var prefs = {};
  try {
    prefs = JSON.parse(localStorage.getItem("templateapp.prefs") || "{}") || {};
  } catch (e) {}

  // O claro é o tema padrão; "seguir o sistema" gravado antes da versão 3 das preferências era o padrão antigo, não
  // escolha, e vira claro (ver PREFERENCES_VERSION em preferences.ts).
  var theme = prefs.theme === "system" && prefs.v !== 3 ? "light" : prefs.theme;
  var systemDark = window.matchMedia && matchMedia("(prefers-color-scheme: dark)").matches;
  var dark = theme === "dark" || (theme === "system" && systemDark);
  var root = document.documentElement;

  root.classList.toggle("dark", dark);
  root.style.colorScheme = dark ? "dark" : "light";
  // A Foundation é a paleta padrão; a escolha gravada só vale a partir da versão 2 das preferências.
  // A paleta desconhecida não casa com nenhum seletor do tema: fica a base. O app valida depois.
  var palette =
    (prefs.v === 2 || prefs.v === 3) && typeof prefs.palette === "string" ? prefs.palette : "foundation";
  if (palette !== "default" && /^[a-z-]+$/.test(palette)) {
    root.setAttribute("data-theme", palette);
  }
  if (prefs.density === "compact") root.setAttribute("data-density", "compact");
})();

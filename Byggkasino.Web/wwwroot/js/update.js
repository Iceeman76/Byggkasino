(() => {
  const currentVersion = versionOf(document);
  const stylesheet = document.createElement("link");
  const stylesheetUrl = new URL("css/app.css", document.baseURI);
  if (currentVersion) {
    const bootScript = JSON.parse(currentVersion).imports["./_framework/dotnet.js"];
    if (bootScript) stylesheetUrl.searchParams.set("v", bootScript);
  }
  stylesheet.rel = "stylesheet";
  stylesheet.href = stylesheetUrl.href;
  stylesheet.setAttribute("blocking", "render");
  document.head.append(stylesheet);

  function versionOf(page) {
    return page.querySelector('script[type="importmap"]')?.textContent.trim();
  }

  document.addEventListener("DOMContentLoaded", () => {
    const notice = document.getElementById("app-update");
    let checking = false;

    async function checkForUpdate() {
      if (!currentVersion || checking || !notice.hidden || document.visibilityState === "hidden") return;

      checking = true;
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 10000);
      try {
        const url = new URL("index.html", document.baseURI);
        url.searchParams.set("_version", Date.now());
        const response = await fetch(url, { cache: "no-store", signal: controller.signal });
        if (!response.ok) return;

        const page = new DOMParser().parseFromString(await response.text(), "text/html");
        const latestVersion = versionOf(page);
        if (latestVersion && latestVersion !== currentVersion) {
          notice.hidden = false;
          notice.querySelector('[role="status"]').textContent = "En ny version finns. Pågående spel avslutas vid omladdning.";
        }
      } catch {
        return;
      } finally {
        clearTimeout(timeout);
        checking = false;
      }
    }

    notice.querySelector("button").addEventListener("click", () => {
      const url = new URL(location.href);
      url.searchParams.set("_version", Date.now());
      location.replace(url);
    });

    window.addEventListener("focus", checkForUpdate);
    document.addEventListener("visibilitychange", checkForUpdate);
    setInterval(checkForUpdate, 60000);
    checkForUpdate();
  });
})();

(() => {
  "use strict";

  const loginView = document.getElementById("login-view");
  const dashboardView = document.getElementById("dashboard-view");
  const loginForm = document.getElementById("login-form");
  const loginError = document.getElementById("login-error");
  const usernameInput = document.getElementById("username");
  const passwordInput = document.getElementById("password");
  const loginButton = document.getElementById("login-button");
  const logoutButton = document.getElementById("logout-button");
  const signedIn = document.getElementById("signed-in");
  const welcomeName = document.getElementById("welcome-name");
  const currencySelect = document.getElementById("currency");
  const periodSelect = document.getElementById("period");
  const refreshButton = document.getElementById("refresh-button");
  const toolbarToggle = document.getElementById("toolbar-toggle");
  const toolbarControls = document.getElementById("toolbar-controls");
  const mobileToolbarQuery = typeof window.matchMedia === "function"
    ? window.matchMedia("(max-width: 720px)")
    : null;
  const statusMessage = document.getElementById("status-message");
  const lastUpdated = document.getElementById("last-updated");
  const sessionIdleLimitMs = 30 * 60 * 1000;
  let refreshTimer = 0;
  let idleTimer = 0;
  let lastUserActivity = 0;
  let dashboardGeneration = 0;
  let dashboardRequestSequence = 0;

  const money = value => new Intl.NumberFormat("fa-IR", { maximumFractionDigits: 2 }).format(Number(value || 0));
  const number = value => new Intl.NumberFormat("fa-IR", { maximumFractionDigits: 2 }).format(Number(value || 0));

  async function request(path, options = {}) {
    const response = await fetch(path, {
      credentials: "same-origin",
      cache: "no-store",
      redirect: "error",
      ...options
    });
    if (response.status === 204) return null;
    let payload = null;
    try { payload = await response.json(); } catch (_) { payload = null; }
    if (!response.ok) {
      const error = new Error(payload && payload.message ? payload.message : "درخواست انجام نشد.");
      error.status = response.status;
      throw error;
    }
    return payload;
  }

  function setBusy(busy) {
    loginButton.disabled = busy;
    loginButton.textContent = busy ? "در حال بررسی…" : "ورود امن";
  }

  function clearDashboardData() {
    document.getElementById("metrics").replaceChildren();
    ["recent-table", "draft-table", "pending-table", "products-table"].forEach(id =>
      document.getElementById(id).replaceChildren());
    lastUpdated.textContent = "";
    setStatus("");
  }

  function scheduleIdleTimeout() {
    window.clearTimeout(idleTimer);
    if (dashboardView.hidden || !lastUserActivity) return;
    const remaining = Math.max(0, sessionIdleLimitMs - (Date.now() - lastUserActivity));
    idleTimer = window.setTimeout(expireSession, remaining);
  }

  function expireSession() {
    const logout = request("/api/logout", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: "{}"
    }).catch(() => null);
    showLogin("نشست پس از ۳۰ دقیقه بی‌کاری پایان یافت؛ دوباره وارد شوید.");
    return logout;
  }

  function markUserActivity() {
    if (dashboardView.hidden) return;
    const now = Date.now();
    if (now - lastUserActivity < 1000) return;
    lastUserActivity = now;
    scheduleIdleTimeout();
  }

  function showLogin(message = "") {
    dashboardGeneration += 1;
    dashboardRequestSequence += 1;
    window.clearInterval(refreshTimer);
    window.clearTimeout(idleTimer);
    refreshTimer = 0;
    idleTimer = 0;
    lastUserActivity = 0;
    dashboardView.hidden = true;
    loginView.hidden = false;
    signedIn.hidden = true;
    welcomeName.textContent = "";
    loginError.textContent = message;
    passwordInput.value = "";
    clearDashboardData();
    if (!usernameInput.value) usernameInput.focus(); else passwordInput.focus();
  }

  function showDashboard(displayName) {
    dashboardGeneration += 1;
    loginView.hidden = true;
    dashboardView.hidden = false;
    signedIn.hidden = false;
    welcomeName.textContent = displayName || "کاربر محلی";
    loginError.textContent = "";
    lastUserActivity = Date.now();
    scheduleIdleTimeout();
    window.clearInterval(refreshTimer);
    refreshTimer = window.setInterval(() => {
      if (document.hidden || dashboardView.hidden) return;
      if (Date.now() - lastUserActivity >= sessionIdleLimitMs) {
        expireSession();
        return;
      }
      loadDashboard();
    }, 60000);
    loadDashboard();
  }

  function setStatus(message, failed = false) {
    statusMessage.textContent = message || "";
    statusMessage.classList.toggle("is-error", Boolean(failed));
  }

  function setToolbarExpanded(expanded) {
    const isExpanded = Boolean(expanded);
    toolbarToggle.setAttribute("aria-expanded", String(isExpanded));
    toolbarControls.hidden = !isExpanded;
  }

  function applyToolbarViewportMode() {
    setToolbarExpanded(!mobileToolbarQuery || !mobileToolbarQuery.matches);
  }

  toolbarToggle.addEventListener("click", () => {
    const isExpanded = toolbarToggle.getAttribute("aria-expanded") === "true";
    setToolbarExpanded(!isExpanded);
  });
  if (mobileToolbarQuery) {
    if (typeof mobileToolbarQuery.addEventListener === "function")
      mobileToolbarQuery.addEventListener("change", applyToolbarViewportMode);
    else if (typeof mobileToolbarQuery.addListener === "function")
      mobileToolbarQuery.addListener(applyToolbarViewportMode);
  }
  applyToolbarViewportMode();

  function createCell(row, value) {
    const cell = document.createElement("td");
    cell.textContent = value === null || value === undefined || value === "" ? "—" : String(value);
    row.appendChild(cell);
  }

  function renderTable(tableId, columns, rows, makeValues) {
    const table = document.getElementById(tableId);
    table.replaceChildren();
    const head = document.createElement("thead");
    const headerRow = document.createElement("tr");
    columns.forEach(title => {
      const cell = document.createElement("th");
      cell.scope = "col";
      cell.textContent = title;
      headerRow.appendChild(cell);
    });
    head.appendChild(headerRow);
    table.appendChild(head);

    const body = document.createElement("tbody");
    if (!rows || rows.length === 0) {
      const row = document.createElement("tr");
      const cell = document.createElement("td");
      cell.colSpan = columns.length;
      cell.className = "empty-cell";
      cell.textContent = "موردی برای نمایش نیست.";
      row.appendChild(cell);
      body.appendChild(row);
    } else {
      rows.forEach(item => {
        const row = document.createElement("tr");
        makeValues(item).forEach(value => createCell(row, value));
        body.appendChild(row);
      });
    }
    table.appendChild(body);
  }

  function renderMetrics(data) {
    const metrics = [
      ["خرید قطعی", money(data.purchases) + " " + data.currency],
      ["خرید متفرقه", money(data.miscPurchases) + " " + data.currency],
      ["فروش قطعی", money(data.sales) + " " + data.currency],
      ["پرداخت منظورشده در مانده", money(data.paid) + " " + data.currency],
      ["دریافت منظورشده در مانده", money(data.received) + " " + data.currency],
      ["مطالبات", money(data.receivables) + " " + data.currency],
      ["بدهی‌ها", money(data.payables) + " " + data.currency],
      ["پیش‌نویس‌ها", number(data.draftCount)],
      ["وزن ناخالص خرید", number(data.grossPurchased) + " کیلوگرم"],
      ["وزن پیش از افت خرید", number(data.weightBeforeLossPurchased) + " کیلوگرم"],
      ["افت محاسبه‌شدهٔ خرید", number(data.lossPurchased) + " کیلوگرم"],
      ["وزن خالص خرید", number(data.netPurchased) + " کیلوگرم"],
      ["وزن ناخالص فروش", number(data.grossSold) + " کیلوگرم"],
      ["وزن پیش از افت فروش", number(data.weightBeforeLossSold) + " کیلوگرم"],
      ["افت محاسبه‌شدهٔ فروش", number(data.lossSold) + " کیلوگرم"],
      ["وزن خالص فروش", number(data.netSold) + " کیلوگرم"],
      ["سبدهای خرید", number(data.baskets) + " عدد"]
    ];
    const root = document.getElementById("metrics");
    root.replaceChildren();
    metrics.forEach((entry, index) => {
      const card = document.createElement("article");
      card.className = "metric-card" + (index < 3 ? " metric-accent" : "");
      const label = document.createElement("span");
      label.className = "metric-label";
      label.textContent = entry[0];
      const value = document.createElement("strong");
      value.className = "metric-value";
      value.textContent = entry[1];
      card.append(label, value);
      root.appendChild(card);
    });
  }

  async function loadDashboard() {
    if (dashboardView.hidden) return;
    const generation = dashboardGeneration;
    const requestSequence = ++dashboardRequestSequence;
    refreshButton.disabled = true;
    setStatus("در حال خواندن اطلاعات محلی…");
    try {
      const query = new URLSearchParams({ currency: currencySelect.value, period: periodSelect.value });
      const data = await request("/api/dashboard?" + query.toString());
      if (generation !== dashboardGeneration || requestSequence !== dashboardRequestSequence || dashboardView.hidden) return;
      const currencyUnits = Array.isArray(data.currencyUnits) ? [...new Set(data.currencyUnits.filter(unit => typeof unit === "string" && unit.trim()))] : [];
      if (currencyUnits.length > 0) {
        currencySelect.replaceChildren(...currencyUnits.map(unit => {
          const option = document.createElement("option");
          option.value = unit;
          option.textContent = unit;
          return option;
        }));
        currencySelect.value = currencyUnits.includes(data.currency) ? data.currency : currencyUnits[0];
      }
      renderMetrics(data);
      renderTable("recent-table", ["شماره", "تاریخ", "نوع", "طرف حساب", "وضعیت", "مبلغ", "مانده"], data.recent,
        row => [row.number, row.date, row.kind, row.party, row.status, money(row.amount) + " " + data.currency, money(row.balance) + " " + data.currency]);
      renderTable("draft-table", ["شماره", "تاریخ", "طرف حساب", "وضعیت", "مانده"], data.drafts,
        row => [row.number, row.date, row.party, row.status, money(row.balance) + " " + data.currency]);
      renderTable("pending-table", ["شماره", "طرف حساب", "روش", "مرجع", "تاریخ / سررسید", "مبلغ"], data.pending,
        row => [row.number, row.party, row.method, row.reference, row.dueDate, money(row.amount) + " " + data.currency]);
      renderTable("products-table", ["نوع محصول / بار", "نام محصول", "گرید / درجه", "بسته‌بندی", "سبد", "ناخالص ثبت‌شده", "پیش از افت", "افت ردیف", "خالص"], data.products,
        row => [row.productType, row.productName, row.grade, row.packaging, number(row.baskets),
          number(row.grossKg) + " کیلوگرم", number(row.weightBeforeLossKg) + " کیلوگرم",
          number(row.lossKg) + " کیلوگرم", number(row.netKg) + " کیلوگرم"]);
      lastUpdated.textContent = "آخرین بازخوانی: " + (data.refreshedAt || "—");
      const notes = ["مبنای ذخیرهٔ مبلغ‌ها ریال است؛ برچسب ارز سند باعث تفکیک نمی‌شود و اعداد با نرخ تنظیم‌شده به واحد نمایش تبدیل شده‌اند.", "پرداخت/دریافت بر پایهٔ ماندهٔ فعلی سند است؛ این عدد تأیید مستقل مدرک مبدأ نیست."];
      if (data.unknownCount > 0) notes.push(number(data.unknownCount) + " سند با نوع تأییدنشده از جمع قطعی خارج است.");
      if (data.legacyCount > 0) notes.push(number(data.legacyCount) + " پرداخت قدیمی در ماندهٔ فعلی اثر دارد، اما مدرک مبدأ آن تأیید نشده و نیازمند تطبیق است.");
      if (data.listsTruncated) notes.push("برای سرعت، حداکثر ۱۲ سند اخیر و ۱۰۰ ردیف از فهرست‌های پیش‌نویس، انتظار و خرید نمایش داده می‌شود.");
      setStatus(notes.join(" · "));
    } catch (error) {
      if (generation !== dashboardGeneration || requestSequence !== dashboardRequestSequence || dashboardView.hidden) return;
      if (error.status === 401) { showLogin("نشست پایان یافته است؛ دوباره وارد شوید."); return; }
      clearDashboardData();
      setStatus(error.message || "بازخوانی انجام نشد.", true);
    } finally {
      if (requestSequence === dashboardRequestSequence) refreshButton.disabled = false;
    }
  }

  loginForm.addEventListener("submit", async event => {
    event.preventDefault();
    loginError.textContent = "";
    setBusy(true);
    try {
      const result = await request("/api/login", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ username: usernameInput.value, password: passwordInput.value })
      });
      passwordInput.value = "";
      showDashboard(result.displayName);
    } catch (error) {
      passwordInput.value = "";
      loginError.textContent = error.message || "ورود انجام نشد.";
      passwordInput.focus();
    } finally {
      setBusy(false);
    }
  });

  logoutButton.addEventListener("click", async () => {
    logoutButton.disabled = true;
    try {
      await request("/api/logout", { method: "POST", headers: { "Content-Type": "application/json" }, body: "{}" });
      showLogin("از نشست راه‌دور خارج شدید.");
    } catch (error) {
      showLogin(error.message || "خروج انجام شد؛ برای اطمینان صفحه را ببندید.");
    } finally {
      logoutButton.disabled = false;
    }
  });

  refreshButton.addEventListener("click", loadDashboard);
  currencySelect.addEventListener("change", loadDashboard);
  periodSelect.addEventListener("change", loadDashboard);
  ["pointerdown", "pointermove", "keydown", "touchstart", "wheel"].forEach(type =>
    document.addEventListener(type, markUserActivity, { passive: true }));
  document.addEventListener("visibilitychange", () => {
    if (document.hidden || dashboardView.hidden) return;
    if (!lastUserActivity || Date.now() - lastUserActivity >= sessionIdleLimitMs) expireSession();
    else scheduleIdleTimeout();
  });

  request("/api/session")
    .then(session => showDashboard(session.displayName))
    .catch(() => showLogin());
})();

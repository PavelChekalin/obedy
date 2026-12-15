(function () {
  var menu = null;
  var selected = {};
  var priceById = {};
  var closed = false;
  var lastSig = "";
  var userStartedPicking = false;

  var nameInput = document.getElementById("name");
  var dayEl = document.getElementById("day");
  var noteEl = document.getElementById("note");
  var menuEl = document.getElementById("menu");
  var sumEl = document.getElementById("sum");
  var sendBtn = document.getElementById("send");
  var toastEl = document.getElementById("toast");
  var closedEl = document.getElementById("closed");
  var errorEl = document.getElementById("error");
  var toastTimer = null;

  function showToast(text) {
    toastEl.textContent = text;
    toastEl.hidden = false;
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(function () { toastEl.hidden = true; }, 2500);
  }

  function formatDate(ds) {
    if (!ds || ds.length < 10) return ds || "";
    return ds.substr(8, 2) + "." + ds.substr(5, 2) + "." + ds.substr(0, 4);
  }

  function renderMenu() {
    menuEl.innerHTML = "";
    if (!menu) return;
    var cats = menu.categories || [];
    for (var i = 0; i < cats.length; i++) {
      var cat = cats[i];
      var section = document.createElement("section");
      section.className = "card category";
      var h = document.createElement("h2");
      h.textContent = cat.name;
      section.appendChild(h);
      var items = cat.items || [];
      for (var j = 0; j < items.length; j++) {
        section.appendChild(renderItem(items[j]));
      }
      menuEl.appendChild(section);
    }
    updateSummary();
  }

  function renderItem(item) {
    var row = document.createElement("div");
    row.className = "item";
    row.setAttribute("data-id", String(item.id));
    var qtyNow = selected[item.id] || 0;
    if (qtyNow > 0) row.className += " has";

    var info = document.createElement("div");
    info.className = "info";

    var nm = document.createElement("div");
    nm.className = "iname";
    nm.textContent = item.name;
    info.appendChild(nm);

    if (item.desc) {
      var d = document.createElement("div");
      d.className = "idesc";
      d.textContent = item.desc;
      info.appendChild(d);
    }

    var meta = document.createElement("div");
    meta.className = "imeta";
    meta.textContent = item.price + " \u20BD" + (item.weight ? " \u00B7 " + item.weight + " \u0433" : "");
    info.appendChild(meta);
    row.appendChild(info);

    var stepper = document.createElement("div");
    stepper.className = "stepper";

    var minus = document.createElement("button");
    minus.type = "button";
    minus.className = "step";
    minus.textContent = "\u2212";
    minus.setAttribute("aria-label", "Уменьшить");
    minus.disabled = closed;
    minus.onclick = function () { change(item.id, -1); };

    var qty = document.createElement("span");
    qty.className = "qty";
    qty.textContent = String(qtyNow);

    var plus = document.createElement("button");
    plus.type = "button";
    plus.className = "step";
    plus.textContent = "+";
    plus.setAttribute("aria-label", "Увеличить");
    plus.disabled = closed;
    plus.onclick = function () { change(item.id, 1); };

    stepper.appendChild(minus);
    stepper.appendChild(qty);
    stepper.appendChild(plus);
    row.appendChild(stepper);
    return row;
  }

  function change(id, delta) {
    if (closed) return;
    userStartedPicking = true;
    var cur = selected[id] || 0;
    var next = cur + delta;
    if (next < 0) next = 0;
    if (next > 99) next = 99;
    if (next === 0) delete selected[id]; else selected[id] = next;

    var rows = menuEl.querySelectorAll(".item");
    for (var i = 0; i < rows.length; i++) {
      if (rows[i].getAttribute("data-id") === String(id)) {
        rows[i].querySelector(".qty").textContent = String(next);
        if (next > 0) rows[i].className = "item has"; else rows[i].className = "item";
        break;
      }
    }
    updateSummary();
  }

  function updateSummary() {
    var total = 0;
    for (var id in selected) {
      if (!Object.prototype.hasOwnProperty.call(selected, id)) continue;
      var price = priceById[id] || 0;
      total += price * selected[id];
    }
    sumEl.textContent = String(total);
    sendBtn.disabled = closed || !menu || !!menu.error;
  }

  function setClosed(isClosed) {
    closed = !!isClosed;
    closedEl.hidden = !closed;
    if (menu) menu.closed = closed;
    renderMenu();
  }

  function applyMenu(data) {
    menu = data;
    priceById = {};
    var cats = data.categories || [];
    for (var i = 0; i < cats.length; i++) {
      var items = cats[i].items || [];
      for (var j = 0; j < items.length; j++) {
        priceById[items[j].id] = items[j].price;
      }
    }
    if (data.error) {
      errorEl.textContent = data.error;
      errorEl.hidden = false;
    } else {
      errorEl.hidden = true;
    }
    if (data.dayName) dayEl.textContent = data.dayName + ", " + formatDate(data.date);
    noteEl.textContent = data.note || "";

    // убрать выбранное, чего больше нет в меню
    for (var id in selected) {
      if (!Object.prototype.hasOwnProperty.call(selected, id)) continue;
      if (!Object.prototype.hasOwnProperty.call(priceById, id)) delete selected[id];
    }

    closed = !!data.closed;
    closedEl.hidden = !closed;

    var sig = JSON.stringify(data.categories || []) + "|" + (closed ? "1" : "0");
    if (sig !== lastSig || !menuEl.firstChild) {
      lastSig = sig;
      renderMenu();
    } else {
      sendBtn.disabled = closed || !!menu.error;
      updateSummary();
    }
  }

  function loadMenu() {
    return fetch("/api/menu", { cache: "no-store" })
      .then(function (r) { return r.json(); })
      .then(function (data) {
        applyMenu(data);
      })
      .catch(function () {
        errorEl.textContent = "Нет связи с сервером. Проверь, что ПК включён и ты в общей сети.";
        errorEl.hidden = false;
      });
  }

  function loadMyOrder() {
    var nm = nameInput.value.trim();
    if (!nm) return;
    fetch("/api/myorder?name=" + encodeURIComponent(nm), { cache: "no-store" })
      .then(function (r) { return r.json(); })
      .then(function (data) {
        if (nameInput.value.trim() !== nm) return;
        if (userStartedPicking) return;
        var map = {};
        var items = (data && data.items) || [];
        for (var i = 0; i < items.length; i++) {
          if (items[i].qty > 0) map[items[i].id] = items[i].qty;
        }
        selected = map;
        if (menu) renderMenu();
      })
      .catch(function () {});
  }

  function submitOrder() {
    var nm = nameInput.value.trim();
    if (!nm) {
      nameInput.focus();
      showToast("Введите имя");
      return;
    }
    var items = [];
    for (var id in selected) {
      if (!Object.prototype.hasOwnProperty.call(selected, id)) continue;
      items.push({ id: parseInt(id, 10), qty: selected[id] });
    }
    sendBtn.disabled = true;
    fetch("/api/order", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ name: nm, items: items })
    })
      .then(function (r) { return r.json(); })
      .then(function (res) {
        sendBtn.disabled = closed;
        if (res && res.ok) {
          showToast(items.length ? "Заказ отправлен" : "Заказ отменён");
          nameInput.value = "";
          selected = {};
          userStartedPicking = false;
          if (menu) renderMenu();
          loadMenu();
        } else {
          showToast((res && res.error) ? res.error : "Не удалось отправить");
          if (res && res.error && res.error.indexOf("закрыт") >= 0) loadMenu();
        }
      })
      .catch(function () {
        sendBtn.disabled = closed;
        showToast("Нет связи с сервером");
      });
  }

  try { localStorage.removeItem("obedy_name"); } catch (e) {}

  nameInput.addEventListener("input", function () {
    selected = {};
    userStartedPicking = false;
    if (menu) renderMenu();
  });
  nameInput.addEventListener("change", function () {
    loadMyOrder();
  });
  sendBtn.onclick = submitOrder;

  loadMenu();
  setInterval(loadMenu, 60000);
})();

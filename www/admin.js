(function () {
  var pin = "";
  var timer = null;

  var loginEl = document.getElementById("login");
  var pinInput = document.getElementById("pin");
  var loginBtn = document.getElementById("loginBtn");
  var loginErr = document.getElementById("loginErr");
  var panel = document.getElementById("panel");
  var dayEl = document.getElementById("day");
  var peopleCount = document.getElementById("peopleCount");
  var grandTotal = document.getElementById("grandTotal");
  var closedBanner = document.getElementById("closedBanner");
  var closeBtn = document.getElementById("closeBtn");
  var totalsEl = document.getElementById("totals");
  var peopleEl = document.getElementById("people");
  var updatedEl = document.getElementById("updated");

  function formatDate(ds) {
    if (!ds || ds.length < 10) return ds || "";
    return ds.substr(8, 2) + "." + ds.substr(5, 2) + "." + ds.substr(0, 4);
  }

  function showLogin(err) {
    panel.hidden = true;
    loginEl.hidden = false;
    loginErr.hidden = !err;
    loginErr.textContent = err || "";
    pinInput.focus();
  }

  function showPanel() {
    loginEl.hidden = true;
    panel.hidden = false;
  }

  function clear(el) {
    while (el.firstChild) el.removeChild(el.firstChild);
  }

  function render(data) {
    dayEl.textContent = (data.dayName ? data.dayName + ", " : "") + formatDate(data.date);
    peopleCount.textContent = String(data.peopleCount || 0);
    grandTotal.textContent = String(data.grandTotal || 0) + " \u20BD";
    closedBanner.hidden = !data.closed;
    closeBtn.textContent = data.closed ? "Открыть приём" : "Закрыть приём";

    clear(totalsEl);
    var totals = data.totals || [];
    if (!totals.length) {
      var empty1 = document.createElement("div");
      empty1.className = "empty";
      empty1.textContent = "Пока заказов нет";
      totalsEl.appendChild(empty1);
    } else {
      for (var i = 0; i < totals.length; i++) {
        var t = totals[i];
        var row = document.createElement("div");
        row.className = "totrow";

        var q = document.createElement("div");
        q.className = "totqty";
        q.textContent = String(t.qty);

        var nm = document.createElement("div");
        nm.className = "totname";
        var nmName = document.createElement("div");
        nmName.textContent = t.name;
        nm.appendChild(nmName);
        if (t.category) {
          var cat = document.createElement("div");
          cat.className = "totcat";
          cat.textContent = t.category;
          nm.appendChild(cat);
        }

        var sum = document.createElement("div");
        sum.className = "totsum";
        sum.textContent = String(t.sum || 0) + " \u20BD";

        row.appendChild(q);
        row.appendChild(nm);
        row.appendChild(sum);
        totalsEl.appendChild(row);
      }
    }

    clear(peopleEl);
    var people = data.people || [];
    if (!people.length) {
      var empty2 = document.createElement("div");
      empty2.className = "empty";
      empty2.textContent = "Пока никто не заказал";
      peopleEl.appendChild(empty2);
    } else {
      for (var p = 0; p < people.length; p++) {
        var person = people[p];
        var block = document.createElement("div");
        block.className = "person";

        var head = document.createElement("div");
        head.className = "personhead";
        var nameEl = document.createElement("div");
        nameEl.textContent = person.name;
        var totalEl = document.createElement("div");
        totalEl.textContent = String(person.total || 0) + " \u20BD";
        head.appendChild(nameEl);
        head.appendChild(totalEl);
        block.appendChild(head);

        var items = person.items || [];
        for (var k = 0; k < items.length; k++) {
          var it = items[k];
          var line = document.createElement("div");
          line.className = "personitem";
          line.textContent = it.qty + " \u00D7 " + it.name + " — " + (it.sum || 0) + " \u20BD";
          block.appendChild(line);
        }
        peopleEl.appendChild(block);
      }
    }

    var now = new Date();
    updatedEl.textContent = "Обновлено " +
      (now.getHours() < 10 ? "0" : "") + now.getHours() + ":" +
      (now.getMinutes() < 10 ? "0" : "") + now.getMinutes() + ":" +
      (now.getSeconds() < 10 ? "0" : "") + now.getSeconds();
  }

  function refresh(showErr) {
    if (!pin) return;
    fetch("/api/summary?pin=" + encodeURIComponent(pin), { cache: "no-store" })
      .then(function (r) {
        if (r.status === 403) {
          throw new Error("pin");
        }
        return r.json();
      })
      .then(function (data) {
        showPanel();
        render(data);
      })
      .catch(function (err) {
        if (err && err.message === "pin") {
          try { localStorage.removeItem("obedy_pin"); } catch (e) {}
          pin = "";
          stopTimer();
          showLogin("Неверный код");
        } else if (showErr) {
          showLogin("Нет связи с сервером");
        }
      });
  }

  function startTimer() {
    stopTimer();
    timer = setInterval(function () { refresh(false); }, 5000);
  }

  function stopTimer() {
    if (timer) { clearInterval(timer); timer = null; }
  }

  function login() {
    var value = pinInput.value.replace(/\s/g, "");
    if (!value) { pinInput.focus(); return; }
    pin = value;
    try { localStorage.setItem("obedy_pin", pin); } catch (e) {}
    refresh(true);
    startTimer();
  }

  function toggleClosed() {
    if (!pin) return;
    var willClose = !closedBanner || closedBanner.hidden;
    fetch("/api/close", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ pin: pin, closed: willClose })
    })
      .then(function (r) {
        if (r.status === 403) throw new Error("pin");
        return r.json();
      })
      .then(function () { refresh(false); })
      .catch(function (err) {
        if (err && err.message === "pin") {
          pin = "";
          stopTimer();
          showLogin("Неверный код");
        }
      });
  }

  loginBtn.onclick = login;
  pinInput.addEventListener("keydown", function (e) {
    if (e.key === "Enter") login();
  });
  closeBtn.onclick = toggleClosed;

  var params = {};
  try {
    var query = window.location.search.substring(1).split("&");
    for (var i = 0; i < query.length; i++) {
      var eq = query[i].indexOf("=");
      if (eq > 0) params[query[i].substring(0, eq)] = decodeURIComponent(query[i].substring(eq + 1));
    }
  } catch (e) {}

  if (params.pin) {
    pinInput.value = params.pin;
    login();
  } else {
    try {
      var saved = localStorage.getItem("obedy_pin");
      if (saved) { pinInput.value = saved; login(); }
    } catch (e) {}
  }

  document.addEventListener("visibilitychange", function () {
    if (!document.hidden && pin) refresh(false);
  });

  window.onbeforeunload = stopTimer;
})();

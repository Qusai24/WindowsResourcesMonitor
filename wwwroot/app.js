(() => {
    "use strict";

    const $ = (id) => document.getElementById(id);
    const hasChart = typeof Chart !== "undefined";
    const hasSignalR = typeof signalR !== "undefined";

    const st = {
        drivers: [],
        sort: { key: "name", dir: 1 },
        historySize: 120,
        cpuThreshold: 90,
        ramThreshold: 90,
        gpuThreshold: 95,
        cpuTempThreshold: 85,
        gpuTempThreshold: 85,
        diskThreshold: 90,
        lastUpdate: null,
        alerts: [],
        logs: []
    };

    const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const fmtBytes = (b) => (b >= 1073741824 ? (b / 1073741824).toFixed(1) + " GB" : Math.round(b / 1048576) + " MB");
    const fmtTime = (iso) => new Date(iso).toLocaleTimeString();

    function fmtUptime(sec) {
        const d = Math.floor(sec / 86400);
        const h = Math.floor((sec % 86400) / 3600);
        const m = Math.floor((sec % 3600) / 60);
        return d > 0 ? `${d}d ${h}h ${m}m` : `${h}h ${m}m`;
    }

    function toast(message, ok) {
        const el = $("toast");
        el.textContent = message;
        el.className = "toast " + (ok ? "ok" : "bad");
        el.hidden = false;
        clearTimeout(toast.t);
        toast.t = setTimeout(() => (el.hidden = true), 7000);
    }

    function setConnection(kind) {
        const el = $("connection");
        const map = {
            connected: ["Live", "pill pill-on"],
            reconnecting: ["Reconnecting\u2026", "pill pill-wait"],
            disconnected: ["Disconnected", "pill pill-off"]
        };
        const [text, cls] = map[kind];
        el.textContent = text;
        el.className = cls;
    }

    // ------------------------------------------------------------ charts
    function makeChart(canvasId, color, fillRgba) {
        if (!hasChart) return null;
        return new Chart($(canvasId), {
            type: "line",
            data: {
                labels: [],
                datasets: [
                    {
                        label: "Usage %",
                        data: [],
                        borderColor: color,
                        backgroundColor: fillRgba,
                        fill: true,
                        tension: 0.15,
                        pointRadius: 0,
                        borderWidth: 1.75
                    },
                    {
                        label: "Threshold",
                        data: [],
                        borderColor: "#ef4444",
                        borderDash: [5, 5],
                        pointRadius: 0,
                        borderWidth: 1,
                        fill: false
                    }
                ]
            },
            options: {
                animation: false,
                responsive: true,
                maintainAspectRatio: false,
                interaction: { intersect: false, mode: "index" },
                plugins: { legend: { display: false } },
                scales: {
                    y: {
                        min: 0,
                        max: 100,
                        ticks: {
                            color: "#7e8696",
                            font: { family: "'Cascadia Code', 'Consolas', monospace", size: 11 },
                            callback: (v) => v + "%"
                        },
                        grid: { color: "#191d26" }
                    },
                    x: {
						ticks: {
							color: "#7e8696",
							font: { family: "'Cascadia Code', 'Consolas', monospace", size: 10 },
							maxTicksLimit: window.innerWidth <= 640 ? 4 : 6,
							maxRotation: 0
						},
						grid: { display: false }
					}
                }
            }
        });
    }

    const cpuChart = makeChart("cpuChart", "#f5d061", "rgba(212, 175, 55, 0.12)");
    const gpuChart = makeChart("gpuChart", "#38bdf8", "rgba(56, 189, 248, 0.12)");
    const ramChart = makeChart("ramChart", "#cbd5e1", "rgba(148, 163, 184, 0.10)");
    if (!hasChart) $("chartNotice").hidden = false;

    function setChart(chart, points, threshold) {
        if (!chart) return;
        chart.data.labels = points.map((p) => fmtTime(p.timestamp));
        chart.data.datasets[0].data = points.map((p) => p.value);
        chart.data.datasets[1].data = points.map(() => threshold);
        chart.update("none");
    }

    function pushPoint(chart, ts, value, threshold) {
        if (!chart) return;
        chart.data.labels.push(fmtTime(ts));
        chart.data.datasets[0].data.push(value);
        chart.data.datasets[1].data.push(threshold);
        while (chart.data.labels.length > st.historySize) {
            chart.data.labels.shift();
            chart.data.datasets.forEach((d) => d.data.shift());
        }
        chart.update("none");
    }

    // ------------------------------------------------------------ metrics / cards
    function applyMetrics(m, addToCharts) {
        if (!m) return;

        // CPU
        $("cpuValue").textContent = m.cpuPercent.toFixed(1) + "%";
        $("cpuBar").style.width = m.cpuPercent + "%";
        $("cpuBar").classList.toggle("hot", m.cpuPercent > st.cpuThreshold);
        $("cpuValue").classList.toggle("bad", m.cpuPercent > st.cpuThreshold);

        // RAM
        $("ramValue").textContent = m.ramPercent.toFixed(1) + "%";
        $("ramBar").style.width = m.ramPercent + "%";
        $("ramBar").classList.toggle("hot", m.ramPercent > st.ramThreshold);
        $("ramValue").classList.toggle("bad", m.ramPercent > st.ramThreshold);
        $("totalRam").textContent = fmtBytes(m.totalMemoryBytes);
        $("availRam").textContent = fmtBytes(m.availableMemoryBytes);

        // Hardware Sensors (CPU / GPU / Fans)
        const hw = m.hardware || {};
        if (hw.cpuName) $("cpuSensorTag").textContent = hw.cpuName;
        $("cpuTemp").textContent = hw.cpuTempC != null ? hw.cpuTempC.toFixed(0) + "\u00b0C" : "N/A";
        $("cpuTemp").style.color = hw.cpuTempC != null && hw.cpuTempC > st.cpuTempThreshold ? "var(--bad)" : "";
        $("cpuPower").textContent = hw.cpuPowerW != null ? hw.cpuPowerW.toFixed(0) + "W" : "N/A";

        if (hw.gpuName) $("gpuSensorTag").textContent = hw.gpuName;
        const gpuLoad = hw.gpuLoadPercent ?? 0;
        $("gpuValue").textContent = hw.gpuLoadPercent != null ? gpuLoad.toFixed(1) + "%" : "N/A";
        $("gpuBar").style.width = gpuLoad + "%";
        $("gpuBar").classList.toggle("hot", gpuLoad > st.gpuThreshold);
        $("gpuValue").classList.toggle("bad", gpuLoad > st.gpuThreshold);
        $("gpuTemp").textContent = hw.gpuTempC != null ? hw.gpuTempC.toFixed(0) + "\u00b0C" : "N/A";
        $("gpuTemp").style.color = hw.gpuTempC != null && hw.gpuTempC > st.gpuTempThreshold ? "var(--bad)" : "";
        $("gpuVram").textContent = (hw.gpuVramUsedMb != null && hw.gpuVramTotalMb != null)
            ? `${(hw.gpuVramUsedMb / 1024).toFixed(1)} / ${(hw.gpuVramTotalMb / 1024).toFixed(0)} GB`
            : "N/A";

        // Network & Uptime
        if (m.uptimeSeconds != null) $("uptimeValue").textContent = fmtUptime(m.uptimeSeconds);
        if (m.network) {
            $("netDown").textContent = m.network.downloadMbps.toFixed(1);
            $("netUp").textContent = m.network.uploadMbps.toFixed(1);
            $("netTotals").textContent = `RX ${fmtBytes(m.network.totalBytesReceived)} \u00b7 TX ${fmtBytes(m.network.totalBytesSent)}`;
        }

        // Disks
        const disks = m.disks || [];
        $("diskList").innerHTML = disks.length
            ? disks.map((d) => `
          <div class="disk-item">
            <div class="disk-top">
              <span class="disk-name">${esc(d.name)} <span style="color:var(--muted);font-weight:400">(${esc(d.label)})</span></span>
              <span class="disk-meta">${fmtBytes(d.freeBytes)} free / ${fmtBytes(d.totalBytes)} (${d.usedPercent.toFixed(1)}%)</span>
            </div>
            <div class="disk-bar"><div class="${d.usedPercent > st.diskThreshold ? "hot" : ""}" style="width:${d.usedPercent}%"></div></div>
          </div>`).join("")
            : '<div class="empty">No fixed drives reported.</div>';

        // Fans
        const fans = hw.fans || [];
        $("fanList").innerHTML = fans.map((f) => `<span class="fan-chip">${esc(f.name)}: <strong>${f.rpm} RPM</strong></span>`).join("");

        // Top Processes
        const procs = m.topProcesses || [];
        $("procBody").innerHTML = procs.length
            ? procs.map((p) => `<tr>
          <td class="mono" style="color:var(--muted)">${p.pid}</td>
          <td class="mono">${esc(p.name)}</td>
          <td class="mono" style="color:${p.cpuPercent > 50 ? "var(--gold-bright)" : "var(--text)"}">${p.cpuPercent.toFixed(1)}%</td>
          <td class="mono">${fmtBytes(p.memoryBytes)}</td>
        </tr>`).join("")
            : '<tr><td colspan="4" class="empty">No process data.</td></tr>';

        st.lastUpdate = new Date(m.timestamp);
        $("lastUpdate").textContent = st.lastUpdate.toLocaleTimeString();

        if (addToCharts) {
            pushPoint(cpuChart, m.timestamp, m.cpuPercent, st.cpuThreshold);
            pushPoint(gpuChart, m.timestamp, gpuLoad, st.gpuThreshold);
            pushPoint(ramChart, m.timestamp, m.ramPercent, st.ramThreshold);
        }
    }

    function applyStatus(s) {
        const el = $("statusValue");
        el.textContent = s.status;
        el.className = "value " + (s.status === "Running" ? "ok" : s.status === "Degraded" ? "warn" : "");
        $("statusDetail").textContent = s.detail || "All loops nominal";
    }

    setInterval(() => {
        if (!st.lastUpdate) return;
        const age = Math.max(0, Math.round((Date.now() - st.lastUpdate.getTime()) / 1000));
        $("lastAgo").textContent = age + "s ago" + (age > 10 ? " (stale)" : "");
    }, 1000);

    // ------------------------------------------------------------ drivers table
    function stateClass(state) {
        const s = (state || "").toLowerCase();
        if (s === "running") return "running";
        if (s === "stopped") return "stopped";
        if (s === "unknown" || s === "") return "unknown";
        return "other";
    }

    function renderDrivers() {
        const q = $("search").value.trim().toLowerCase();
        const f = $("stateFilter").value;
        const { key, dir } = st.sort;

        const rows = st.drivers
            .filter((d) => {
                const cls = stateClass(d.state);
                if (f !== "all" && !(f === cls || (f === "other" && (cls === "other" || cls === "unknown")))) return false;
                return !q || [d.name, d.displayName, d.pathName, d.status, d.startMode].some((v) => (v || "").toLowerCase().includes(q));
            })
            .sort((a, b) => dir * String(a[key] ?? "").localeCompare(String(b[key] ?? ""), undefined, { sensitivity: "base" }));

        $("driverCount").textContent = `[${rows.length} / ${st.drivers.length}]`;

        $("driverBody").innerHTML = rows.length
            ? rows.map((d) => `<tr>
          <td>${esc(d.name)}</td>
          <td>${esc(d.displayName)}</td>
          <td><span class="badge ${stateClass(d.state)}">${esc(d.state)}</span></td>
          <td>${esc(d.startMode)}</td>
          <td>${esc(d.status)}</td>
          <td class="path">${esc(d.pathName || "")}</td></tr>`).join("")
            : `<tr><td colspan="6" class="empty">No drivers match the current filter.</td></tr>`;

        document.querySelectorAll("th[data-sort]").forEach((th) => {
            th.classList.remove("asc", "desc");
            if (th.dataset.sort === key) th.classList.add(dir === 1 ? "asc" : "desc");
        });
    }

    function applyDrivers(u) {
        st.drivers = u.drivers || [];
        $("runningCount").textContent = u.running;
        $("stoppedCount").textContent = u.stopped;
        renderDrivers();
    }

    document.querySelectorAll("th[data-sort]").forEach((th) =>
        th.addEventListener("click", () => {
            const key = th.dataset.sort;
            st.sort = { key, dir: st.sort.key === key ? -st.sort.dir : 1 };
            renderDrivers();
        }));
    $("search").addEventListener("input", renderDrivers);
    $("stateFilter").addEventListener("change", renderDrivers);

    // ------------------------------------------------------------ alerts
    function renderAlerts() {
        const list = $("alertList");
        if (!st.alerts.length) {
            list.innerHTML = '<li class="empty">No alerts recorded in current session.</li>';
            return;
        }
        list.innerHTML = st.alerts.slice(0, 30).map((a) => `
      <li class="${esc(String(a.severity).toLowerCase())}" data-alert="${esc(a.id)}">
        <div><strong>${a.isTest ? "[TEST] " : ""}${esc(a.title)}</strong> &mdash; ${esc(a.message)}</div>
        <div class="meta">${new Date(a.timestamp).toLocaleString()} &middot; ${esc(a.key)}</div>
        <div class="delivery" data-delivery="${esc(a.id)}">${esc(a.delivery || "Delivering\u2026")}</div>
      </li>`).join("");
    }

    function addAlert(a) {
        if (st.alerts.some((x) => x.id === a.id)) return;
        st.alerts.unshift(a);
        st.alerts = st.alerts.slice(0, 50);
        renderAlerts();
    }

    function applyDelivery(u) {
        const text = (u.results || []).map((r) => `${r.provider} ${r.success ? "\u2713" : "\u2717" + (r.error ? " (" + r.error + ")" : "")}`).join("  \u00b7  ") || "No provider enabled";
        const a = st.alerts.find((x) => x.id === u.alertId);
        if (a) a.delivery = text;
        const el = document.querySelector(`[data-delivery="${CSS.escape(u.alertId)}"]`);
        if (el) el.textContent = text;
    }

    // ------------------------------------------------------------ service logs
    function renderLogs() {
        const box = $("logBox");
        if (!box) return;
        const filter = $("logLevelFilter")?.value || "all";
        const items = st.logs.filter((l) => filter === "all" || l.level.toLowerCase() === filter.toLowerCase());

        box.innerHTML = items.length
            ? items.slice(0, 100).map((l) => `
          <div class="log-line">
            <span class="log-ts">${fmtTime(l.timestamp)}</span>
            <span class="log-lvl ${esc(l.level.toLowerCase())}">${esc(l.level.slice(0, 4))}</span>
            <span class="log-cat" title="${esc(l.category)}">${esc(l.category)}</span>
            <span class="log-msg">${esc(l.message)}</span>
          </div>`).join("")
            : '<div class="empty">No log entries match the current level.</div>';
    }

    function addLog(entry) {
        st.logs.unshift(entry);
        if (st.logs.length > 150) st.logs.length = 150;
        renderLogs();
    }

    $("logLevelFilter")?.addEventListener("change", renderLogs);



    // ------------------------------------------------------------ snapshot
    function applySnapshot(s) {
        st.historySize = s.historySize;
        st.cpuThreshold = s.cpuThresholdPercent;
        st.ramThreshold = s.ramThresholdPercent;
        st.gpuThreshold = s.gpuThresholdPercent ?? 95;
        st.cpuTempThreshold = s.cpuTempThresholdC ?? 85;
        st.gpuTempThreshold = s.gpuTempThresholdC ?? 85;
        st.diskThreshold = s.diskThresholdPercent ?? 90;
        st.alerts = (s.recentAlerts || []).slice();
        renderAlerts();
        st.logs = (s.recentLogs || []).slice();
        renderLogs();

        $("hostname").textContent = s.hostname;
        applyStatus({ status: s.status, detail: s.statusDetail });
        setChart(cpuChart, s.cpuHistory || [], st.cpuThreshold);
        setChart(gpuChart, s.gpuHistory || [], st.gpuThreshold);
        setChart(ramChart, s.ramHistory || [], st.ramThreshold);
        applyMetrics(s.metrics, false);
        applyDrivers(s.drivers);
        st.alerts = (s.recentAlerts || []).slice();
        renderAlerts();
    }

    // ------------------------------------------------------------ test alert
    $("testAlert").addEventListener("click", async () => {
        const btn = $("testAlert");
        btn.disabled = true;
        const label = btn.innerHTML;
        btn.textContent = "Dispatching\u2026";
        try {
            const res = await fetch("/api/alerts/test", { method: "POST", headers: { "X-Requested-With": "dashboard" } });
            let body = null;
            try { body = await res.json(); } catch { }
            const detail = (body?.results || []).map((r) => `${r.provider}: ${r.success ? "OK" : "failed" + (r.error ? " - " + r.error : "")}`).join("; ");
            toast((body?.message || `Request failed (HTTP ${res.status}).`) + (detail ? "  " + detail : ""), res.ok && body?.success);
        } catch {
            toast("Could not reach the monitoring service.", false);
        } finally {
            btn.disabled = false;
            btn.innerHTML = label;
        }
    });

    // ------------------------------------------------------------ settings modal
    // ------------------------------------------------------------ settings modal
    const modal = $("settingsModal");
    const closeModal = () => { if (modal) modal.hidden = true; };

    const formatDuration = (sec) => {
        sec = Number(sec);
        if (sec === 0) return "Off (0s)";
        if (sec < 60) return `${sec}s`;
        if (sec % 3600 === 0) return `${sec / 3600}h`;
        const m = Math.floor(sec / 60);
        const s = sec % 60;
        return s ? `${m}m ${s}s` : `${m}m`;
    };

    const syncSlider = (input) => {
        if (!input) return;
        const min = Number(input.min || 0);
        const max = Number(input.max || 100);
        const val = Number(input.value || 0);
        const pct = max > min ? ((val - min) / (max - min)) * 100 : 0;
        input.style.setProperty("--fill", `${pct}%`);

        const out = $(input.id.replace("cfg", "val"));
        if (!out) return;
        if (input.dataset.format === "duration") {
            out.textContent = formatDuration(val);
        } else {
            out.innerHTML = `${val}${input.dataset.unit || ""}`;
        }
    };

    modal?.querySelectorAll('input[type="range"]').forEach((slider) => {
        slider.addEventListener("input", () => syncSlider(slider));
    });

    modal?.querySelectorAll(".tab-btn").forEach((btn) => {
        btn.addEventListener("click", () => {
            modal.querySelectorAll(".tab-btn").forEach((b) => b.classList.remove("active"));
            modal.querySelectorAll(".tab-pane").forEach((p) => (p.hidden = true));
            btn.classList.add("active");
            const pane = $(btn.dataset.tab);
            if (pane) pane.hidden = false;
        });
    });

    const syncChannelCard = (checkbox) => {
        const card = $(checkbox?.dataset?.channel);
        if (card) card.classList.toggle("disabled", !checkbox.checked);
    };

    ["ntfyEnabled", "discordEnabled", "emailEnabled"].forEach((id) => {
        const cb = $(id);
        cb?.addEventListener("change", () => syncChannelCard(cb));
    });

    const pick = (obj, ...keys) => {
        if (!obj) return undefined;
        for (const k of keys) {
            const match = Object.keys(obj).find((ok) => ok.toLowerCase() === k.toLowerCase());
            if (match !== undefined && obj[match] !== null) return obj[match];
        }
        return undefined;
    };

    $("openSettings")?.addEventListener("click", async () => {
        try {
            const res = await fetch("/api/settings");
            if (!res.ok) throw new Error(`HTTP ${res.status}`);
            const data = await res.json();
            const m = data.monitoring || {};
            const a = data.alerts || {};
            const ntfy = data.ntfy || {};
            const discord = data.discord || {};
            const email = data.email || {};

            const setVal = (id, val) => { const el = $(id); if (el && val !== undefined) el.value = val; };

            setVal("cfgCpuThreshold", m.cpuThresholdPercent ?? 90);
            setVal("cfgRamThreshold", m.ramThresholdPercent ?? 90);
            setVal("cfgGpuThreshold", m.gpuThresholdPercent ?? 95);
            setVal("cfgCpuTemp", m.cpuTempThresholdC ?? 85);
            setVal("cfgGpuTemp", m.gpuTempThresholdC ?? 85);
            setVal("cfgDiskThreshold", m.diskThresholdPercent ?? 90);

            setVal("cfgPollSec", m.pollIntervalSeconds ?? 1);
            setVal("cfgDriverPollSec", m.driverPollIntervalSeconds ?? 10);
            setVal("cfgHistorySize", m.historySize ?? 120);
            setVal("cfgMaxDrivers", m.maxDriverAlertsPerScan ?? 5);
            if ($("cfgEnableSensors")) $("cfgEnableSensors").checked = m.enableHardwareSensors !== false;

            setVal("cfgCpuCool", a.cpuCooldownSeconds ?? 300);
            setVal("cfgRamCool", a.ramCooldownSeconds ?? 300);
            setVal("cfgGpuCool", a.gpuCooldownSeconds ?? 300);
            setVal("cfgTempCool", a.temperatureCooldownSeconds ?? 300);
            setVal("cfgDiskCool", a.diskCooldownSeconds ?? 3600);
            setVal("cfgDriverCool", a.driverCooldownSeconds ?? 300);

            modal.querySelectorAll('input[type="range"]').forEach(syncSlider);

            // Channels
            $("ntfyEnabled").checked = Boolean(pick(ntfy, "enabled"));
            setVal("ntfyServerUrl", pick(ntfy, "serverUrl", "url") ?? "https://ntfy.sh");
            setVal("ntfyTopic", pick(ntfy, "topic") ?? "");
            setVal("ntfyToken", pick(ntfy, "accessToken", "token") ?? "");

            $("discordEnabled").checked = Boolean(pick(discord, "enabled"));
            setVal("discordWebhook", pick(discord, "webhookUrl", "url") ?? "");
            setVal("discordUsername", pick(discord, "username") ?? "");

            $("emailEnabled").checked = Boolean(pick(email, "enabled"));
            setVal("emailHost", pick(email, "smtpHost", "host") ?? "");
            setVal("emailPort", pick(email, "smtpPort", "port") ?? 587);
            setVal("emailUser", pick(email, "username", "user") ?? "");
            setVal("emailPass", pick(email, "password", "pass") ?? "");
            setVal("emailFrom", pick(email, "fromAddress", "from") ?? "");
            setVal("emailTo", pick(email, "toAddress", "to") ?? "");
            $("emailSsl").checked = pick(email, "useSsl", "enableSsl") !== false;

            ["ntfyEnabled", "discordEnabled", "emailEnabled"].forEach((id) => syncChannelCard($(id)));

            modal.hidden = false;
        } catch (err) {
            toast("Settings error: " + (err?.message || "failed to load"), false);
        }
    });

    $("closeSettings")?.addEventListener("click", closeModal);
    $("cancelSettings")?.addEventListener("click", closeModal);
    modal?.addEventListener("click", (e) => { if (e.target === modal) closeModal(); });

    $("settingsForm")?.addEventListener("submit", async (e) => {
        e.preventDefault();
        const saveBtn = $("saveSettings");
        saveBtn.disabled = true;

        const payload = {
            monitoring: {
                pollIntervalSeconds: Number($("cfgPollSec").value),
                cpuThresholdPercent: Number($("cfgCpuThreshold").value),
                ramThresholdPercent: Number($("cfgRamThreshold").value),
                gpuThresholdPercent: Number($("cfgGpuThreshold").value),
                cpuTempThresholdC: Number($("cfgCpuTemp").value),
                gpuTempThresholdC: Number($("cfgGpuTemp").value),
                diskThresholdPercent: Number($("cfgDiskThreshold").value),
                enableHardwareSensors: $("cfgEnableSensors").checked,
                driverPollIntervalSeconds: Number($("cfgDriverPollSec").value),
                historySize: Number($("cfgHistorySize").value),
                maxDriverAlertsPerScan: Number($("cfgMaxDrivers").value)
            },
            alerts: {
                cpuCooldownSeconds: Number($("cfgCpuCool").value),
                ramCooldownSeconds: Number($("cfgRamCool").value),
                gpuCooldownSeconds: Number($("cfgGpuCool").value),
                temperatureCooldownSeconds: Number($("cfgTempCool").value),
                diskCooldownSeconds: Number($("cfgDiskCool").value),
                driverCooldownSeconds: Number($("cfgDriverCool").value)
            },
            ntfy: {
                Enabled: $("ntfyEnabled").checked,
                ServerUrl: $("ntfyServerUrl").value.trim(),
                Topic: $("ntfyTopic").value.trim(),
                AccessToken: $("ntfyToken").value.trim()
            },
            discord: {
                Enabled: $("discordEnabled").checked,
                WebhookUrl: $("discordWebhook").value.trim(),
                Username: $("discordUsername").value.trim()
            },
            email: {
                Enabled: $("emailEnabled").checked,
                SmtpHost: $("emailHost").value.trim(),
                SmtpPort: Number($("emailPort").value) || 587,
                Username: $("emailUser").value.trim(),
                Password: $("emailPass").value,
                FromAddress: $("emailFrom").value.trim(),
                ToAddress: $("emailTo").value.trim(),
                UseSsl: $("emailSsl").checked
            }
        };

        try {
            const res = await fetch("/api/settings", {
                method: "POST",
                headers: { "Content-Type": "application/json", "X-Requested-With": "dashboard" },
                body: JSON.stringify(payload)
            });
            const body = await res.json();
            toast(body.message || "Settings updated.", res.ok && body.success);
            if (res.ok && body.success) closeModal();
        } catch {
            toast("Could not save settings.", false);
        } finally {
            saveBtn.disabled = false;
        }
    });

    // ------------------------------------------------------------ SignalR
    if (!hasSignalR) {
        setConnection("disconnected");
        toast("SignalR client failed to load (needs access to cdn.jsdelivr.net).", false);
        return;
    }

    const connection = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/monitoring")
        .withAutomaticReconnect({ nextRetryDelayInMilliseconds: (ctx) => (ctx.previousRetryCount === 0 ? 0 : Math.min(1000 * 2 ** ctx.previousRetryCount, 15000)) })
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    connection.on("snapshot", applySnapshot);
    connection.on("metrics", (m) => applyMetrics(m, true));
    connection.on("drivers", applyDrivers);
    connection.on("status", applyStatus);
    connection.on("alert", addAlert);
    connection.on("alertDelivery", applyDelivery);
    connection.on("log", addLog);
    connection.onreconnecting(() => setConnection("reconnecting"));
    connection.onreconnected(() => setConnection("connected"));
    connection.onclose(() => { setConnection("disconnected"); setTimeout(start, 3000); });

    async function start() {
        try {
            await connection.start();
            setConnection("connected");
        } catch {
            setConnection("disconnected");
            setTimeout(start, 3000);
        }
    }

    start();
})();
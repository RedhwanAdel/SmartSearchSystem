// ============================================================
// حالة التطبيق
// ============================================================
const state = {
    mode: "general",           // "general" | "content"
    history: { general: [], content: [] },
    charts: { status: null, department: null },
};

const el = {
    chatScroll: document.getElementById("chatScroll"),
    chatForm: document.getElementById("chatForm"),
    chatInput: document.getElementById("chatInput"),
    resultsPanel: document.getElementById("resultsPanel"),
    emptyState: document.getElementById("emptyState"),
    modeButtons: document.querySelectorAll(".mode-btn"),
    providerSelect: document.getElementById("providerSelect"),
    reindexBtn: document.getElementById("reindexBtn"),
    recordPicker: document.getElementById("recordPicker"),
    recordNumberInput: document.getElementById("recordNumberInput"),
};

const STATUS_CLASS_MAP = {
    "قيد التنفيذ": "status-inprogress",
    "في انتظار الرد": "status-waiting",
    "بانتظار الرد": "status-waiting",
    "بانتظار موافقة": "status-waiting",
    "مكتملة": "status-done",
    "تم الرد": "status-done",
    "معتمد": "status-done",
    "معلقة": "status-pending",
    "معلّقة": "status-pending",
    "مرفوضة": "status-pending",
};

function statusClass(status) {
    return STATUS_CLASS_MAP[status] || "status-default";
}

// ============================================================
// تبديل الأوضاع (البحث العام / البحث في محتوى المعاملة)
// ============================================================
el.modeButtons.forEach((btn) => {
    btn.addEventListener("click", () => {
        el.modeButtons.forEach((b) => b.classList.remove("active"));
        btn.classList.add("active");
        state.mode = btn.dataset.mode;

        el.recordPicker.style.display = state.mode === "content" ? "flex" : "none";
        renderChatHistory();
        resetResultsPanel();
    });
});

function resetResultsPanel() {
    el.resultsPanel.innerHTML = "";
    const empty = document.createElement("div");
    empty.className = "empty-state";
    empty.textContent =
        state.mode === "general"
            ? "ستظهر نتائج البحث والتوزيعات الإحصائية هنا بعد إرسال أول سؤال."
            : "اذكر رقم السجل إن عرفته، أو فقط صف محتواه في سؤالك مباشرةً - ستظهر التفاصيل أو قائمة مرشحين للاختيار هنا.";
    el.resultsPanel.appendChild(empty);
}

// ============================================================
// إرسال الرسائل
// ============================================================
el.chatForm.addEventListener("submit", async (e) => {
    e.preventDefault();
    const message = el.chatInput.value.trim();
    if (!message) return;

    el.chatInput.value = "";
    appendChatBubble("user", message);
    state.history[state.mode].push({ role: "user", content: message });

    const loadingBubble = appendChatBubble("assistant", "...جارِ التفكير", true);

    try {
        if (state.mode === "general") {
            await handleGeneralSearch(message, loadingBubble);
        } else {
            await handleContentSearch(message, loadingBubble);
        }
    } catch (err) {
        loadingBubble.querySelector(".msg-bubble").textContent =
            "حدث خطأ أثناء الاتصال بالخادم: " + err.message;
    }
});

function appendChatBubble(role, text, loading = false) {
    const wrap = document.createElement("div");
    wrap.className = "chat-msg " + role;
    wrap.innerHTML = `
    <div class="msg-avatar">${role === "user" ? "👤" : "🤖"}</div>
    <div class="msg-bubble${loading ? " loading" : ""}">${escapeHtml(text)}</div>
  `;
    el.chatScroll.appendChild(wrap);
    el.chatScroll.scrollTop = el.chatScroll.scrollHeight;
    return wrap;
}

function renderChatHistory() {
    el.chatScroll.innerHTML = "";
    const turns = state.history[state.mode];
    if (turns.length === 0) {
        appendChatBubble(
            "assistant",
            state.mode === "general"
                ? "مرحباً! اسألني عن أي إحصائية أو معاملة عبر كامل الأرشيف، مثال: «كم عدد المعاملات المتأخرة في أمانة منطقة الرياض؟»."
                : "اذكر رقم المعاملة أو المستند إن كان معروفاً لديك، وإلا فقط صف ما تتذكره من محتواه " +
                "(موضوعه، جهة مرسلة، تفاصيل...) وسأحاول تحديده لك تلقائياً."
        );
        return;
    }
    turns.forEach((t) => appendChatBubble(t.role, t.content));
}

function escapeHtml(str) {
    const div = document.createElement("div");
    div.textContent = str;
    return div.innerHTML;
}

// ============================================================
// البحث العام
// ============================================================
async function handleGeneralSearch(message, loadingBubble) {
    const res = await fetch("/api/search/general", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
            message,
            history: state.history.general.slice(0, -1),
            chatProvider: el.providerSelect.value,
            page: 1,
            pageSize: 20,
        }),
    });

    if (!res.ok) throw new Error(`فشل الطلب (${res.status})`);
    const data = await res.json();

    loadingBubble.classList.remove("loading");
    loadingBubble.querySelector(".msg-bubble").textContent = data.answer;
    loadingBubble.querySelector(".msg-bubble").classList.remove("loading");
    state.history.general.push({ role: "assistant", content: data.answer });

    renderGeneralResults(data);
}

function renderGeneralResults(data) {
    el.resultsPanel.innerHTML = "";

    // --- شريط الإجمالي ---
    const totalCard = document.createElement("div");
    totalCard.className = "card total-banner";
    totalCard.innerHTML = `
    <div>
      <div style="font-size:13px;color:var(--gray-600);margin-bottom:4px;">إجمالي النتائج المطابقة</div>
      <div class="total-number">${data.total}</div>
    </div>
    <div style="font-size:12px;color:var(--gray-400);">عرض أفضل ${data.results.length} نتيجة مرتبة حسب الصلة (هجين نصي + دلالي)</div>
  `;
    el.resultsPanel.appendChild(totalCard);

    // --- جدول النتائج ---
    const tableCard = document.createElement("div");
    tableCard.className = "card";
    tableCard.innerHTML = `<h3>النتائج</h3>`;
    const table = document.createElement("table");
    table.className = "results-table";
    table.innerHTML = `
    <thead>
      <tr>
        <th>النوع</th>
        <th>الرقم</th>
        <th>العنوان</th>
        <th>الجهة</th>
        <th>الحالة</th>
        <th>التاريخ</th>
      </tr>
    </thead>
    <tbody></tbody>
  `;
    const tbody = table.querySelector("tbody");
    data.results.forEach((r) => {
        const tr = document.createElement("tr");
        tr.innerHTML = `
      <td><span class="type-chip">${sourceTypeLabel(r.sourceType)}</span></td>
      <td>${escapeHtml(r.number)}</td>
      <td>${escapeHtml(r.title)}</td>
      <td>${escapeHtml(r.department || "-")}</td>
      <td><span class="status-badge ${statusClass(r.status)}">${escapeHtml(r.status || "-")}</span></td>
      <td>${r.primaryDate ? new Date(r.primaryDate).toLocaleDateString("ar-EG") : "-"}</td>
    `;
        tr.addEventListener("click", () => jumpToContentSearch(r.number));
        tbody.appendChild(tr);
    });
    tableCard.appendChild(table);
    el.resultsPanel.appendChild(tableCard);

    // --- الرسوم البيانية (التوزيعات) ---
    const chartsCard = document.createElement("div");
    chartsCard.className = "card";
    chartsCard.innerHTML = `<h3>التوزيع الإحصائي</h3>
    <div class="charts-row">
      <div class="chart-box"><canvas id="statusChart"></canvas></div>
      <div class="chart-box"><canvas id="deptChart"></canvas></div>
    </div>`;
    el.resultsPanel.appendChild(chartsCard);

    renderCharts(data.aggregations);
}

function sourceTypeLabel(type) {
    return { Document: "وثيقة", Correspondence: "مراسلة", Transaction: "معاملة" }[type] || type;
}

function renderCharts(aggs) {
    if (state.charts.status) state.charts.status.destroy();
    if (state.charts.department) state.charts.department.destroy();

    const statusCtx = document.getElementById("statusChart");
    const deptCtx = document.getElementById("deptChart");
    if (!statusCtx || !deptCtx) return;

    const palette = ["#2563eb", "#22c55e", "#f59e0b", "#ef4444", "#8b5cf6", "#06b6d4", "#84cc16"];

    state.charts.status = new Chart(statusCtx, {
        type: "bar",
        data: {
            labels: aggs.byStatus.map((b) => b.key),
            datasets: [{ data: aggs.byStatus.map((b) => b.count), backgroundColor: palette }],
        },
        options: {
            plugins: { legend: { display: false }, title: { display: true, text: "حسب الحالة", font: { family: "Cairo" } } },
            responsive: true, maintainAspectRatio: false,
        },
    });

    state.charts.department = new Chart(deptCtx, {
        type: "doughnut",
        data: {
            labels: aggs.byDepartment.map((b) => b.key),
            datasets: [{ data: aggs.byDepartment.map((b) => b.count), backgroundColor: palette }],
        },
        options: {
            plugins: { legend: { position: "bottom", labels: { font: { family: "Cairo", size: 10 } } }, title: { display: true, text: "حسب الجهة", font: { family: "Cairo" } } },
            responsive: true, maintainAspectRatio: false,
        },
    });
}

function jumpToContentSearch(number) {
    document.querySelector('.mode-btn[data-mode="content"]').click();
    el.recordNumberInput.value = number;
}

// ============================================================
// البحث في محتوى معاملة محددة
// ============================================================
async function handleContentSearch(message, loadingBubble) {
    const res = await fetch("/api/search/content", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
            recordNumber: el.recordNumberInput.value.trim() || null,
            message,
            history: state.history.content.slice(0, -1),
            chatProvider: el.providerSelect.value,
        }),
    });

    if (!res.ok) throw new Error(`فشل الطلب (${res.status})`);
    const data = await res.json();

    loadingBubble.querySelector(".msg-bubble").textContent = data.answer;
    loadingBubble.querySelector(".msg-bubble").classList.remove("loading");
    state.history.content.push({ role: "assistant", content: data.answer });

    renderContentResults(data);
}

function renderContentResults(data) {
    el.resultsPanel.innerHTML = "";

    // حالة عدم الحسم: النظام يعرض مرشحين ليختار المستخدم بدلاً من تفاصيل سجل واحد
    if (!data.record && data.candidates && data.candidates.length > 0) {
        const candidatesCard = document.createElement("div");
        candidatesCard.className = "card";
        candidatesCard.innerHTML = `<h3>حدد السجل المقصود</h3>`;
        const list = document.createElement("div");
        list.className = "related-list";
        data.candidates.forEach((r) => {
            const item = document.createElement("div");
            item.className = "related-item";
            item.innerHTML = `
        <div>
          <div class="title">${escapeHtml(r.title)} <span style="color:var(--gray-400);font-weight:400;">(${escapeHtml(r.number)})</span></div>
          <div class="meta">${escapeHtml(r.snippet || "")}</div>
        </div>
        <span class="type-chip">${sourceTypeLabel(r.sourceType)}</span>
      `;
            item.title = "اضغط للاختيار، ثم أعد إرسال سؤالك";
            item.addEventListener("click", () => {
                el.recordNumberInput.value = r.number;
                el.chatInput.value = el.chatInput.value || "أخبرني المزيد عن هذا السجل";
                el.chatInput.focus();
            });
            list.appendChild(item);
        });
        candidatesCard.appendChild(list);
        el.resultsPanel.appendChild(candidatesCard);
        return;
    }

    if (data.record) {
        if (el.recordNumberInput.value.trim() === "") el.recordNumberInput.value = data.record.number;

        const summaryCard = document.createElement("div");
        summaryCard.className = "card";
        summaryCard.innerHTML = `
      <h3>ملخص ${sourceTypeLabel(data.record.sourceType)} ${escapeHtml(data.record.number)}
        ${data.autoResolvedFromContent ? '<span class="type-chip" style="margin-inline-start:8px;">🔎 تم تحديده تلقائياً</span>' : ""}
      </h3>
      <div class="summary-grid">
        <div class="label">الموضوع</div><div class="value">${escapeHtml(data.record.title)}</div>
        ${data.record.department ? `<div class="label">الجهة/القسم</div><div class="value">${escapeHtml(data.record.department)}</div>` : ""}
        ${data.record.sender ? `<div class="label">الجهة المرسلة</div><div class="value">${escapeHtml(data.record.sender)}</div>` : ""}
        ${data.record.receiver ? `<div class="label">الجهة المستقبلة</div><div class="value">${escapeHtml(data.record.receiver)}</div>` : ""}
        <div class="label">الحالة</div><div class="value"><span class="status-badge ${statusClass(data.record.status)}">${escapeHtml(data.record.status || "-")}</span></div>
        <div class="label">التاريخ</div><div class="value">${data.record.primaryDate ? new Date(data.record.primaryDate).toLocaleDateString("ar-EG") : "-"}</div>
        ${data.record.attachmentsCount != null ? `<div class="label">عدد المرفقات</div><div class="value">${data.record.attachmentsCount}</div>` : ""}
        ${data.record.lastNote ? `<div class="label">آخر ملاحظة</div><div class="value">${escapeHtml(data.record.lastNote)}</div>` : ""}
      </div>
    `;
        el.resultsPanel.appendChild(summaryCard);
    }

    const relatedCard = document.createElement("div");
    relatedCard.className = "card";
    relatedCard.innerHTML = `<h3>النتائج ذات الصلة</h3>`;
    const list = document.createElement("div");
    list.className = "related-list";

    if (!data.relatedResults || data.relatedResults.length === 0) {
        list.innerHTML = `<div style="color:var(--gray-400);font-size:13px;">لا توجد سجلات ذات صلة حالياً.</div>`;
    } else {
        data.relatedResults.forEach((r) => {
            const item = document.createElement("div");
            item.className = "related-item";
            item.innerHTML = `
        <div>
          <div class="title">${escapeHtml(r.title)}</div>
          <div class="meta">${escapeHtml(r.department || "")} · ${r.primaryDate ? new Date(r.primaryDate).toLocaleDateString("ar-EG") : ""}</div>
        </div>
        <span class="type-chip">${sourceTypeLabel(r.sourceType)}</span>
      `;
            item.addEventListener("click", () => {
                el.recordNumberInput.value = r.number;
            });
            list.appendChild(item);
        });
    }
    relatedCard.appendChild(list);
    el.resultsPanel.appendChild(relatedCard);
}

// ============================================================
// إعادة بناء الفهرس
// ============================================================
el.reindexBtn.addEventListener("click", async () => {
    el.reindexBtn.disabled = true;
    el.reindexBtn.textContent = "⏳ جارِ الفهرسة...";
    try {
        const res = await fetch("/api/index/rebuild", { method: "POST" });
        const data = await res.json();
        if (!res.ok) throw new Error(data.error || "فشلت العملية");
        alert(
            `تمت الفهرسة بنجاح:\nوثائق: ${data.documents}\nمراسلات: ${data.correspondences}\nمعاملات: ${data.transactions}\nالمدة: ${data.duration}`
        );
    } catch (err) {
        alert("فشلت إعادة بناء الفهرس: " + err.message);
    } finally {
        el.reindexBtn.disabled = false;
        el.reindexBtn.textContent = "⟳ إعادة بناء الفهرس";
    }
});

// ============================================================
// التهيئة الأولية
// ============================================================
resetResultsPanel();

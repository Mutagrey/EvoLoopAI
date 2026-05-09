const state = {
  token: sessionStorage.getItem("localAgentToken") || "",
  sessionId: sessionStorage.getItem("localAgentSessionId") || "",
  selectedApprovalId: "",
  approvals: []
};

const elements = {
  tokenForm: document.getElementById("tokenForm"),
  tokenInput: document.getElementById("tokenInput"),
  workspaceLabel: document.getElementById("workspaceLabel"),
  statusPanel: document.getElementById("statusPanel"),
  sessionsList: document.getElementById("sessionsList"),
  refreshButton: document.getElementById("refreshButton"),
  newSessionButton: document.getElementById("newSessionButton"),
  transcript: document.getElementById("transcript"),
  chatForm: document.getElementById("chatForm"),
  messageInput: document.getElementById("messageInput"),
  sendButton: document.getElementById("sendButton"),
  approvalsList: document.getElementById("approvalsList"),
  approvalCount: document.getElementById("approvalCount"),
  diffViewer: document.getElementById("diffViewer"),
  approveButton: document.getElementById("approveButton"),
  rejectButton: document.getElementById("rejectButton")
};

elements.tokenInput.value = state.token;

elements.tokenForm.addEventListener("submit", async event => {
  event.preventDefault();
  state.token = elements.tokenInput.value.trim();
  sessionStorage.setItem("localAgentToken", state.token);
  await refreshAll();
});

elements.refreshButton.addEventListener("click", refreshAll);

elements.newSessionButton.addEventListener("click", () => {
  state.sessionId = "";
  sessionStorage.removeItem("localAgentSessionId");
  renderTranscript([]);
  elements.messageInput.focus();
});

elements.chatForm.addEventListener("submit", async event => {
  event.preventDefault();
  const message = elements.messageInput.value.trim();

  if (!message) {
    return;
  }

  elements.sendButton.disabled = true;
  addMessage("user", message);
  elements.messageInput.value = "";

  try {
    const response = await api("/api/chat", {
      method: "POST",
      body: JSON.stringify({
        sessionId: state.sessionId || null,
        message
      })
    });

    if (response.sessionId) {
      state.sessionId = response.sessionId;
      sessionStorage.setItem("localAgentSessionId", state.sessionId);
    }

    if (response.assistantMessage) {
      addMessage("assistant", response.assistantMessage);
    } else if (response.error) {
      addMessage("error", response.error);
    }

    await refreshLists();
  } catch (error) {
    addMessage("error", error.message);
  } finally {
    elements.sendButton.disabled = false;
    elements.messageInput.focus();
  }
});

elements.approveButton.addEventListener("click", () => decideApproval("approve"));
elements.rejectButton.addEventListener("click", () => decideApproval("reject"));

async function refreshAll() {
  await refreshStatus();
  await refreshLists();
  if (state.sessionId) {
    await loadSessionEvents(state.sessionId);
  }
}

async function refreshStatus() {
  try {
    const status = await api("/api/status");
    elements.workspaceLabel.textContent = status.workspaceRoot;
    elements.statusPanel.innerHTML = "";
    elements.statusPanel.append(
      statusRow("Model", status.model),
      statusRow("Config", status.configExists ? "present" : "missing"),
      statusRow("Pending", String(status.pendingApprovalCount))
    );
  } catch (error) {
    elements.workspaceLabel.textContent = "Disconnected";
    elements.statusPanel.innerHTML = `<div class="empty-state">${escapeHtml(error.message)}</div>`;
  }
}

async function refreshLists() {
  await Promise.all([refreshSessions(), refreshApprovals()]);
}

async function refreshSessions() {
  try {
    const sessions = await api("/api/sessions");
    elements.sessionsList.innerHTML = "";

    if (sessions.length === 0) {
      elements.sessionsList.innerHTML = `<div class="empty-state">No sessions</div>`;
      return;
    }

    for (const session of sessions) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = `list-item${session.id === state.sessionId ? " is-selected" : ""}`;
      button.innerHTML = `
        <span class="item-title">${escapeHtml(session.title || session.id)}</span>
        <span class="item-meta">${escapeHtml(formatDate(session.createdAtUtc))}</span>
      `;
      button.addEventListener("click", async () => {
        state.sessionId = session.id;
        sessionStorage.setItem("localAgentSessionId", state.sessionId);
        await loadSessionEvents(session.id);
        await refreshSessions();
      });
      elements.sessionsList.append(button);
    }
  } catch (error) {
    elements.sessionsList.innerHTML = `<div class="empty-state">${escapeHtml(error.message)}</div>`;
  }
}

async function loadSessionEvents(sessionId) {
  try {
    const events = await api(`/api/sessions/${encodeURIComponent(sessionId)}/events`);
    renderTranscript(events);
  } catch (error) {
    renderTranscript([]);
    addMessage("error", error.message);
  }
}

async function refreshApprovals() {
  try {
    state.approvals = await api("/api/approvals");
    elements.approvalCount.textContent = String(state.approvals.length);
    elements.approvalsList.innerHTML = "";

    if (state.approvals.length === 0) {
      elements.approvalsList.innerHTML = `<div class="empty-state">No pending approvals</div>`;
      selectApproval("");
      return;
    }

    if (!state.approvals.some(approval => approval.id === state.selectedApprovalId)) {
      state.selectedApprovalId = state.approvals[0].id;
    }

    for (const approval of state.approvals) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = `list-item${approval.id === state.selectedApprovalId ? " is-selected" : ""}`;
      button.innerHTML = `
        <span class="item-title">${escapeHtml(approval.targetPaths.join(", "))}</span>
        <span class="item-meta">${escapeHtml(approval.id)}</span>
      `;
      button.addEventListener("click", () => selectApproval(approval.id));
      elements.approvalsList.append(button);
    }

    await selectApproval(state.selectedApprovalId);
  } catch (error) {
    elements.approvalsList.innerHTML = `<div class="empty-state">${escapeHtml(error.message)}</div>`;
    selectApproval("");
  }
}

async function selectApproval(id) {
  state.selectedApprovalId = id;
  elements.approveButton.disabled = !id;
  elements.rejectButton.disabled = !id;

  if (!id) {
    elements.diffViewer.textContent = "";
    return;
  }

  try {
    const approval = await api(`/api/approvals/${encodeURIComponent(id)}`);
    elements.diffViewer.textContent = approval.diff || "";
    for (const item of elements.approvalsList.querySelectorAll(".list-item")) {
      item.classList.toggle("is-selected", item.textContent.includes(id));
    }
  } catch (error) {
    elements.diffViewer.textContent = error.message;
  }
}

async function decideApproval(action) {
  if (!state.selectedApprovalId) {
    return;
  }

  elements.approveButton.disabled = true;
  elements.rejectButton.disabled = true;

  try {
    const response = await api(`/api/approvals/${encodeURIComponent(state.selectedApprovalId)}/${action}`, {
      method: "POST"
    });
    addMessage("assistant", response.message || `${action} complete`);
    state.selectedApprovalId = "";
    await refreshApprovals();
  } catch (error) {
    addMessage("error", error.message);
  }
}

async function api(path, options = {}) {
  if (!state.token) {
    throw new Error("API token required");
  }

  const response = await fetch(path, {
    ...options,
    headers: {
      "Content-Type": "application/json",
      "X-Local-Agent-Token": state.token,
      ...(options.headers || {})
    }
  });

  const text = await response.text();
  const data = parseResponse(text);

  if (!response.ok) {
    throw new Error(data.error || data.message || text || `Request failed: ${response.status}`);
  }

  return data;
}

function parseResponse(text) {
  if (!text) {
    return {};
  }

  try {
    return JSON.parse(text);
  } catch {
    return { message: text };
  }
}

function renderTranscript(events) {
  elements.transcript.innerHTML = "";
  const messages = events
    .filter(event => event.kind === "message")
    .map(event => {
      try {
        return JSON.parse(event.payloadJson);
      } catch {
        return null;
      }
    })
    .filter(Boolean);

  if (messages.length === 0) {
    elements.transcript.innerHTML = `<div class="empty-state">No messages</div>`;
    return;
  }

  for (const message of messages) {
    addMessage(message.role, message.content);
  }
}

function addMessage(role, content) {
  const empty = elements.transcript.querySelector(".empty-state");
  if (empty) {
    empty.remove();
  }

  const article = document.createElement("article");
  article.className = `message ${role}`;
  article.innerHTML = `
    <div class="message-role">${escapeHtml(role)}</div>
    <div class="message-body">${renderMarkdown(content)}</div>
  `;
  enhanceRenderedMessage(article.querySelector(".message-body"));
  elements.transcript.append(article);
  elements.transcript.scrollTop = elements.transcript.scrollHeight;
}

function renderMarkdown(content) {
  const text = String(content ?? "");

  if (typeof window.markdownit !== "function") {
    return escapeHtml(text).replaceAll("\n", "<br>");
  }

  try {
    const renderer = window.markdownit({
      html: Boolean(window.DOMPurify?.sanitize),
      breaks: true,
      linkify: true,
      typographer: true
    });
    const unsafeHtml = renderer.render(text);

    if (typeof window.DOMPurify?.sanitize === "function") {
      return window.DOMPurify.sanitize(unsafeHtml, {
        USE_PROFILES: { html: true },
        ALLOW_DATA_ATTR: false,
        FORBID_ATTR: ["style", "onerror", "onload", "onclick"]
      });
    }

    return unsafeHtml;
  } catch {
    return escapeHtml(text).replaceAll("\n", "<br>");
  }
}

function enhanceRenderedMessage(root) {
  if (!root) {
    return;
  }

  for (const link of root.querySelectorAll("a[href]")) {
    const href = link.getAttribute("href") || "";
    if (!isSafeHref(href)) {
      link.replaceWith(document.createTextNode(link.textContent || href));
      continue;
    }

    link.rel = "noreferrer noopener";
    link.target = "_blank";
  }

  for (const table of root.querySelectorAll("table")) {
    const wrapper = document.createElement("div");
    wrapper.className = "message-table-scroll";
    table.replaceWith(wrapper);
    wrapper.append(table);
  }

  if (window.hljs?.highlightElement) {
    for (const code of root.querySelectorAll("pre code")) {
      window.hljs.highlightElement(code);
    }
  }
}

function isSafeHref(value) {
  if (!value) {
    return false;
  }

  if (value.startsWith("#") || value.startsWith("/") || value.startsWith("./") || value.startsWith("../")) {
    return true;
  }

  try {
    const parsed = new URL(value, window.location.href);
    return ["http:", "https:", "mailto:"].includes(parsed.protocol);
  } catch {
    return false;
  }
}

function statusRow(label, value) {
  const row = document.createElement("div");
  row.className = "status-row";
  row.innerHTML = `<span>${escapeHtml(label)}</span><strong>${escapeHtml(value)}</strong>`;
  return row;
}

function formatDate(value) {
  if (!value) {
    return "";
  }

  return new Intl.DateTimeFormat(undefined, {
    dateStyle: "medium",
    timeStyle: "short"
  }).format(new Date(value));
}

function escapeHtml(value) {
  return String(value ?? "")
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll("\"", "&quot;")
    .replaceAll("'", "&#039;");
}

renderTranscript([]);
refreshAll();

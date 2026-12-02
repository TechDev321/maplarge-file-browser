const browserDialog = document.getElementById("browser");
const openButton = document.getElementById("open-browser");
const closeButton = document.getElementById("close-browser");
const locationElement = document.getElementById("location");
const subtitleElement = document.getElementById("subtitle");
const crumbsElement = document.getElementById("crumbs");
const countsElement = document.getElementById("counts");
const errorElement = document.getElementById("error");
const emptyElement = document.getElementById("empty");
const upButton = document.getElementById("up");
const entriesElement = document.getElementById("entries");
const searchForm = document.getElementById("search");
const queryInput = document.getElementById("query");
const clearSearchButton = document.getElementById("clear-search");
const uploadForm = document.getElementById("upload");
const uploadText = document.getElementById("upload-text");
const fileInput = document.getElementById("file");
const transferBar = document.getElementById("transfer-bar");
const transferElement = document.getElementById("transfer");
const placeButton = document.getElementById("place");
const cancelTransferButton = document.getElementById("cancel-transfer");

let pending = null;
let uploadLimitBytes = null;

openButton.addEventListener("click", () => {
    const state = readState();
    navigate(state.path, state.query);
});

closeButton.addEventListener("click", () => {
    browserDialog.close();
});

browserDialog.addEventListener("close", () => {
    pending = null;
    updateTransfer();
    if (readState().dialog) {
        history.pushState(null, "", location.pathname);
    }
});

browserDialog.addEventListener("click", (event) => {
    if (event.target !== browserDialog) {
        return;
    }

    const box = browserDialog.getBoundingClientRect();
    const inside = event.clientX >= box.left && event.clientX <= box.right
        && event.clientY >= box.top && event.clientY <= box.bottom;
    if (!inside) {
        browserDialog.close();
    }
});

searchForm.addEventListener("submit", (event) => {
    event.preventDefault();
    navigate(readState().path, queryInput.value.trim());
});

queryInput.addEventListener("input", () => {
    clearSearchButton.hidden = queryInput.value.trim() === "";
});

clearSearchButton.addEventListener("click", () => {
    queryInput.value = "";
    clearSearchButton.hidden = true;
    navigate(readState().path, "");
});

uploadForm.addEventListener("submit", (event) => {
    event.preventDefault();
    const file = fileInput.files[0];
    if (!file) {
        showError("Choose a file to upload.");
        return;
    }

    uploadFile(file);
});

fileInput.addEventListener("change", () => {
    const file = fileInput.files[0];
    if (file) {
        uploadFile(file);
    }
});

upButton.addEventListener("click", () => {
    if (upButton.dataset.parent !== undefined) {
        openFolder(upButton.dataset.parent);
    }
});

placeButton.addEventListener("click", () => {
    if (pending) {
        placePending();
    }
});

cancelTransferButton.addEventListener("click", () => {
    pending = null;
    updateTransfer();
});

window.addEventListener("popstate", () => {
    applyUrl();
});

applyUrl();

function readState() {
    const params = new URLSearchParams(location.search);
    const path = params.get("path") ?? "";
    const query = (params.get("query") ?? "").trim();
    return {
        path,
        query,
        dialog: params.get("dialog") === "1" || path !== "" || query !== ""
    };
}

function urlFor(path, query) {
    const params = new URLSearchParams();
    params.set("dialog", "1");
    if (path) {
        params.set("path", path);
    }
    if (query) {
        params.set("query", query);
    }

    const queryString = params.toString();
    return location.pathname + (queryString ? "?" + queryString : "");
}

function navigate(path, query) {
    const next = urlFor(path, query);
    if (next !== location.pathname + location.search) {
        history.pushState(null, "", next);
    }

    return applyUrl();
}

function openFolder(path) {
    return navigate(path, "");
}

function applyUrl() {
    if (!readState().dialog) {
        if (browserDialog.open) {
            browserDialog.close();
        }
        return;
    }

    if (!browserDialog.open) {
        browserDialog.showModal();
    }

    return render();
}

async function render() {
    const state = readState();
    errorElement.hidden = true;
    emptyElement.hidden = true;
    countsElement.textContent = "Loading…";
    entriesElement.replaceChildren();
    queryInput.value = state.query;
    clearSearchButton.hidden = state.query === "";

    const url = state.query
        ? "/api/search?path=" + encodeURIComponent(state.path) + "&query=" + encodeURIComponent(state.query)
        : "/api/browse?path=" + encodeURIComponent(state.path);
    const response = await fetch(url);
    const body = await response.json();
    if (!response.ok) {
        countsElement.textContent = "";
        showError(body.error || "The folder could not be opened.");
        return;
    }

    showListing(body);
}

async function uploadFile(file) {
    errorElement.hidden = true;
    if (uploadLimitBytes !== null && file.size > uploadLimitBytes) {
        showError(uploadLimitMessage(uploadLimitBytes));
        return;
    }

    fileInput.disabled = true;
    uploadText.textContent = "Uploading…";
    const body = new FormData();
    body.append("file", file, file.name);
    try {
        const response = await fetch("/api/upload?path=" + encodeURIComponent(readState().path), {
            method: "POST",
            body
        });
        const payload = await response.json().catch(() => ({}));
        if (!response.ok) {
            showError(uploadFailure(payload, response.status));
            return;
        }

        fileInput.value = "";
        await render();
    } catch {
        showError("The file could not be uploaded.");
    } finally {
        fileInput.disabled = false;
        uploadText.textContent = "Upload";
    }
}

async function deleteEntry(entry) {
    const label = entry.name + (entry.type === "folder" ? "/" : "");
    if (!window.confirm("Delete " + label + "?")) {
        return;
    }

    errorElement.hidden = true;
    const response = await fetch("/api/delete?path=" + encodeURIComponent(entry.path), { method: "POST" });
    if (!response.ok) {
        const payload = await response.json().catch(() => ({}));
        showError(payload.error || "The item could not be deleted.");
        return;
    }

    if (pending && pending.path === entry.path) {
        pending = null;
        updateTransfer();
    }

    await render();
}

async function placePending() {
    const action = pending;
    errorElement.hidden = true;
    placeButton.disabled = true;
    const response = await fetch(
        "/api/" + action.action
        + "?path=" + encodeURIComponent(action.path)
        + "&destination=" + encodeURIComponent(readState().path),
        { method: "POST" });
    const payload = await response.json().catch(() => ({}));
    placeButton.disabled = false;
    if (!response.ok) {
        showError(payload.error || "The item could not be changed.");
        return;
    }

    pending = null;
    updateTransfer();
    await render();
}

function chooseTransfer(action, entry) {
    pending = { action, path: entry.path, name: entry.name };
    errorElement.hidden = true;
    updateTransfer();
    showPendingRow();
}

function updateTransfer() {
    if (!pending) {
        transferBar.hidden = true;
        showPendingRow();
        return;
    }

    const verb = pending.action === "move" ? "Moving" : "Copying";
    transferBar.hidden = false;
    transferElement.textContent = verb + " " + pending.path + ". Open the destination folder, then place it here.";
}

function uploadLimitMessage(bytes) {
    return "The file is larger than the upload limit of " + Number(bytes).toLocaleString("en-US") + " bytes.";
}

function uploadFailure(payload, status) {
    const reason = failureReason(payload);
    if (reason) {
        return reason;
    }

    if (status === 413) {
        return "The file is larger than the upload limit.";
    }

    return "The file could not be uploaded.";
}

function failureReason(payload) {
    if (!payload || typeof payload !== "object") {
        return "";
    }

    if (typeof payload.error === "string" && payload.error) {
        return payload.error;
    }

    const errors = payload.errors;
    if (!errors || typeof errors !== "object") {
        return "";
    }

    for (const messages of Object.values(errors)) {
        if (typeof messages === "string" && messages) {
            return messages;
        }

        if (Array.isArray(messages)) {
            const text = messages.find((item) => typeof item === "string" && item);
            if (text) {
                return text;
            }
        }
    }

    return "";
}

function showError(message) {
    errorElement.hidden = false;
    errorElement.textContent = message;
}

function showListing(listing) {
    if (typeof listing.maxUploadBytes === "number" && listing.maxUploadBytes > 0) {
        uploadLimitBytes = listing.maxUploadBytes;
    }

    const state = readState();
    const parts = listing.path ? listing.path.split("/").filter(Boolean) : [];
    locationElement.textContent = parts.length ? parts[parts.length - 1] : "Home";
    if (state.query) {
        subtitleElement.hidden = false;
        subtitleElement.textContent = "Results for “" + state.query + "”";
    } else {
        subtitleElement.hidden = true;
        subtitleElement.textContent = "";
    }
    showCrumbs(parts);
    countsElement.textContent = formatCounts(listing);

    if (listing.parent === undefined || listing.parent === null) {
        upButton.hidden = true;
        delete upButton.dataset.parent;
    } else {
        upButton.hidden = false;
        upButton.dataset.parent = listing.parent;
    }

    const items = listing.entries.map((entry) => {
        const item = document.createElement("li");
        item.className = "row";
        item.dataset.path = entry.path;
        if (pending && pending.path === entry.path) {
            item.classList.add("pending");
        }

        const name = document.createElement(entry.type === "folder" ? "button" : "a");
        name.className = "name-button";
        if (entry.type === "folder") {
            name.type = "button";
            name.addEventListener("click", () => openFolder(entry.path));
        } else {
            name.href = "/api/download?path=" + encodeURIComponent(entry.path);
            name.download = entry.name;
        }
        const label = document.createElement("span");
        label.className = "truncate";
        label.textContent = entry.name;
        name.title = entry.name;
        name.append(icon(entry.type), label);

        const modified = document.createElement("span");
        modified.className = "modified";
        modified.textContent = formatModified(entry.modified);

        const size = document.createElement("span");
        size.className = "size";
        size.textContent = entry.type === "folder" || entry.size == null ? "—" : formatSize(entry.size);

        const actions = document.createElement("span");
        actions.className = "row-actions";
        actions.append(
            actionButton("Copy", () => chooseTransfer("copy", entry)),
            actionButton("Move", () => chooseTransfer("move", entry)),
            actionButton("Delete", () => deleteEntry(entry), true));

        item.append(name, modified, size, actions);
        return item;
    });
    entriesElement.replaceChildren(...items);
    emptyElement.hidden = items.length > 0;
    emptyElement.textContent = state.query ? "No matching files or folders." : "This folder is empty.";
    updateTransfer();
}

function showCrumbs(parts) {
    if (parts.length === 0) {
        const current = document.createElement("span");
        current.textContent = "Home";
        crumbsElement.replaceChildren(current);
        return;
    }

    const nodes = [crumbButton("Home", "")];
    let acc = "";
    parts.forEach((part, index) => {
        acc = acc ? acc + "/" + part : part;
        const sep = document.createElement("span");
        sep.className = "sep";
        sep.textContent = "/";
        nodes.push(sep);
        if (index === parts.length - 1) {
            const current = document.createElement("span");
            current.textContent = part;
            nodes.push(current);
        } else {
            nodes.push(crumbButton(part, acc));
        }
    });
    crumbsElement.replaceChildren(...nodes);
}

function crumbButton(label, path) {
    const button = document.createElement("button");
    button.type = "button";
    button.textContent = label;
    button.addEventListener("click", () => openFolder(path));
    return button;
}

function showPendingRow() {
    for (const row of entriesElement.querySelectorAll(".row")) {
        row.classList.toggle("pending", pending !== null && row.dataset.path === pending.path);
    }
}

function actionButton(label, onClick, danger) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = danger ? "btn ghost sm danger" : "btn ghost sm";
    button.textContent = label;
    button.addEventListener("click", onClick);
    return button;
}

function icon(type) {
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    svg.setAttribute("viewBox", "0 0 20 20");
    svg.setAttribute("aria-hidden", "true");
    svg.classList.add("icon", type === "folder" ? "folder" : "file");
    svg.innerHTML = type === "folder"
        ? '<path fill="currentColor" d="M2.5 6.2A1.7 1.7 0 0 1 4.2 4.5h3.1l1.4 1.6h6.1a1.7 1.7 0 0 1 1.7 1.7v6.5a1.7 1.7 0 0 1-1.7 1.7H4.2a1.7 1.7 0 0 1-1.7-1.7V6.2z"/>'
        : '<path fill="currentColor" d="M5 2.5h6.1L16 7.4V16a1.5 1.5 0 0 1-1.5 1.5h-9A1.5 1.5 0 0 1 4 16V4a1.5 1.5 0 0 1 1.5-1.5H5z"/><path fill="#fff" d="M11 2.8V7h4.2"/>';
    return svg;
}

function formatCounts(listing) {
    const folders = listing.folderCount + " " + plural(listing.folderCount, "folder");
    const files = listing.fileCount + " " + plural(listing.fileCount, "file");
    let text = folders + " · " + files + " · " + formatSize(listing.totalSize);
    if (listing.truncated) {
        text += " · The list is shortened; the counts are for the whole folder.";
    }

    return text;
}

function formatSize(bytes) {
    if (bytes < 1024) {
        return bytes + " " + plural(bytes, "byte");
    }

    const units = ["KB", "MB", "GB", "TB"];
    let value = bytes / 1024;
    let unit = 0;
    while (value >= 1024 && unit < units.length - 1) {
        value /= 1024;
        unit++;
    }

    const shown = value >= 10 ? value.toFixed(0) : value.toFixed(1);
    return shown + " " + units[unit];
}

function formatModified(value) {
    if (!value) {
        return "—";
    }

    const date = new Date(value);
    if (Number.isNaN(date.getTime())) {
        return "—";
    }

    return date.toLocaleString(undefined, {
        month: "short",
        day: "numeric",
        year: "numeric",
        hour: "numeric",
        minute: "2-digit"
    });
}

function plural(count, word) {
    return count === 1 ? word : word + "s";
}

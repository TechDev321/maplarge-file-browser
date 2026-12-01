const browserDialog = document.getElementById("browser");
const openButton = document.getElementById("open-browser");
const closeButton = document.getElementById("close-browser");
const locationElement = document.getElementById("location");
const countsElement = document.getElementById("counts");
const errorElement = document.getElementById("error");
const upButton = document.getElementById("up");
const entriesElement = document.getElementById("entries");
const searchForm = document.getElementById("search");
const queryInput = document.getElementById("query");
const uploadForm = document.getElementById("upload");
const fileInput = document.getElementById("file");
const transferElement = document.getElementById("transfer");
const transferActions = document.getElementById("transfer-actions");
const placeButton = document.getElementById("place");
const cancelTransferButton = document.getElementById("cancel-transfer");

let pending = null;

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

uploadForm.addEventListener("submit", (event) => {
    event.preventDefault();
    const file = fileInput.files[0];
    if (!file) {
        showError("Choose a file to upload.");
        return;
    }

    uploadFile(file);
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
    countsElement.textContent = "Loading…";
    entriesElement.replaceChildren();
    queryInput.value = state.query;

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
    fileInput.disabled = true;
    const body = new FormData();
    body.append("file", file, file.name);
    const response = await fetch("/api/upload?path=" + encodeURIComponent(readState().path), {
        method: "POST",
        body
    });
    const payload = await response.json().catch(() => ({}));
    fileInput.disabled = false;
    if (!response.ok) {
        showError(payload.error || "The file could not be uploaded.");
        return;
    }

    fileInput.value = "";
    await render();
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
}

function updateTransfer() {
    if (!pending) {
        transferElement.hidden = true;
        transferActions.hidden = true;
        return;
    }

    const verb = pending.action === "move" ? "Moving" : "Copying";
    transferElement.hidden = false;
    transferActions.hidden = false;
    transferElement.textContent = verb + " " + pending.path + ". Open the destination folder, then place it here.";
}

function showError(message) {
    errorElement.hidden = false;
    errorElement.textContent = message;
}

function showListing(listing) {
    const state = readState();
    const folderName = listing.path ? listing.path : "Home";
    locationElement.textContent = state.query ? folderName + " — " + state.query : folderName;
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
        const label = entry.name + (entry.type === "folder" ? "/" : " (" + formatSize(entry.size || 0) + ")");
        if (entry.type === "folder") {
            const button = document.createElement("button");
            button.type = "button";
            button.className = "link";
            button.textContent = label;
            button.addEventListener("click", () => openFolder(entry.path));
            item.append(button);
        } else {
            const link = document.createElement("a");
            link.href = "/api/download?path=" + encodeURIComponent(entry.path);
            link.download = entry.name;
            link.textContent = label;
            item.append(link);
        }

        item.append(actionButton("Delete", () => deleteEntry(entry)));
        item.append(actionButton("Move", () => chooseTransfer("move", entry)));
        item.append(actionButton("Copy", () => chooseTransfer("copy", entry)));
        return item;
    });
    entriesElement.replaceChildren(...items);
    updateTransfer();
}

function actionButton(label, onClick) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = "action";
    button.textContent = label;
    button.addEventListener("click", onClick);
    return button;
}

function formatCounts(listing) {
    const folders = listing.folderCount + " " + plural(listing.folderCount, "folder");
    const files = listing.fileCount + " " + plural(listing.fileCount, "file");
    let text = folders + ", " + files + ", " + formatSize(listing.totalSize);
    if (listing.truncated) {
        text += ". The list is shortened; the counts are for the whole folder.";
    }

    return text;
}

function formatSize(bytes) {
    return bytes + " " + plural(bytes, "byte");
}

function plural(count, word) {
    return count === 1 ? word : word + "s";
}

const locationElement = document.getElementById("location");
const countsElement = document.getElementById("counts");
const errorElement = document.getElementById("error");
const upButton = document.getElementById("up");
const entriesElement = document.getElementById("entries");
const uploadForm = document.getElementById("upload");
const fileInput = document.getElementById("file");

let currentPath = "";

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
    const parent = upButton.dataset.parent;
    if (parent !== undefined) {
        openFolder(parent);
    }
});

openFolder("");

async function openFolder(path) {
    currentPath = path;
    errorElement.hidden = true;
    countsElement.textContent = "Loading…";
    entriesElement.replaceChildren();

    const response = await fetch("/api/browse?path=" + encodeURIComponent(path));
    const body = await response.json();
    if (!response.ok) {
        countsElement.textContent = "";
        errorElement.hidden = false;
        errorElement.textContent = body.error || "The folder could not be opened.";
        return;
    }

    showListing(body);
}

async function uploadFile(file) {
    errorElement.hidden = true;
    fileInput.disabled = true;
    const body = new FormData();
    body.append("file", file, file.name);
    const response = await fetch("/api/upload?path=" + encodeURIComponent(currentPath), {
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
    await openFolder(currentPath);
}

function showError(message) {
    errorElement.hidden = false;
    errorElement.textContent = message;
}

function showListing(listing) {
    locationElement.textContent = listing.path ? listing.path : "Home";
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

        return item;
    });
    entriesElement.replaceChildren(...items);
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

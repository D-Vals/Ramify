import { RequestError, savedPrograms } from "./api.js";

export function bindSavedPrograms(editor) {
    const byId = id => document.getElementById(id);
    const dialog = byId("saved-programs");
    const launch = byId("saved-programs-button");
    const form = byId("saved-program-form");
    const list = byId("saved-program-list");
    const name = byId("saved-program-name");
    const capacity = byId("saved-program-capacity");
    const strategy = byId("saved-program-strategy");
    const status = byId("saved-program-status");
    const open = byId("open-program");
    const remove = byId("delete-program");
    const refresh = byId("refresh-programs");
    const save = byId("save-program");
    const update = byId("update-program");
    let opened = "";
    let originalSource = editor.value;
    let busy = false;
    let needsRefresh = true;

    function sync() {
        if (opened && !Array.from(list.options).some(option => option.value === opened)) opened = "";
        open.disabled = remove.disabled = busy || needsRefresh || !list.value;
        save.disabled = busy || needsRefresh;
        update.disabled = save.disabled || !opened || opened !== list.value;
        refresh.disabled = busy;
    }

    async function loadList(preferred = list.value) {
        needsRefresh = true;
        const items = await savedPrograms();
        if (!Array.isArray(items) || items.length > 128 || !items.every(isProgram) ||
            new Set(items.map(item => item.id)).size !== items.length) throw invalidResponse();
        list.replaceChildren(new Option("Choose a saved program", ""),
            ...items.map(item => new Option(item.name, item.id)));
        if (items.some(item => item.id === preferred)) list.value = preferred;
        needsRefresh = false;
    }

    async function operate(action, mutation = false) {
        if (busy) return;
        busy = true;
        sync();
        try {
            await action();
        } catch (error) {
            status.textContent = error instanceof RequestError ? error.message : "The library request failed.";
            if (mutation) {
                try {
                    await loadList();
                    status.textContent += " Library refreshed. Review the saved programs before trying again.";
                } catch {
                    status.textContent += " Refresh the library before making changes.";
                }
            }
        } finally {
            busy = false;
            sync();
        }
    }

    launch.addEventListener("click", () => {
        dialog.showModal();
        refresh.click();
    });
    dialog.addEventListener("close", () => launch.focus());
    list.addEventListener("change", sync);
    refresh.addEventListener("click", () => operate(async () => {
        await loadList();
        status.textContent = list.length === 1 ? "No saved programs." : "Library refreshed.";
    }));
    open.addEventListener("click", () => operate(async () => {
        const id = list.value;
        const priorSource = editor.value;
        if (priorSource !== originalSource && !confirm("Replace your edited source with this saved program?")) return;
        const program = await savedPrograms("GET", id);
        if (!isProgramWithSource(program) || program.id !== id) throw invalidResponse();
        if (!dialog.open || list.value !== id || editor.value !== priorSource) return;
        opened = program.id;
        name.value = program.name;
        capacity.value = program.capacity;
        strategy.value = program.strategy;
        originalSource = editor.value = program.source;
        status.textContent = "Program opened in the editor.";
    }));
    form.addEventListener("submit", event => {
        event.preventDefault();
        if (needsRefresh || event.submitter?.disabled) return;
        const id = event.submitter === update ? opened : "";
        const content = { name: name.value, source: editor.value, capacity: Number(capacity.value), strategy: Number(strategy.value) };
        operate(async () => {
            const program = await savedPrograms(id ? "PUT" : "POST", id, content);
            if (!isProgramWithSource(program) || (id && program.id !== id)) throw invalidResponse();
            await loadList(program.id);
            opened = program.id;
            name.value = program.name;
            originalSource = program.source;
            status.textContent = "Program saved.";
        }, true);
    });
    remove.addEventListener("click", () => operate(async () => {
        const id = list.value;
        if (!confirm("Delete this saved program?")) return;
        if (await savedPrograms("DELETE", id) !== undefined) throw invalidResponse();
        await loadList("");
        status.textContent = "Program deleted.";
    }, true));
    sync();
}

function isProgram(item) {
    return item && typeof item.id === "string" && /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(item.id) &&
        typeof item.name === "string" && item.name.length >= 1 && item.name.length <= 80 &&
        [64, 256, 1024, 4096].includes(item.capacity) && [0, 1].includes(item.strategy) &&
        typeof item.createdAt === "string" && Number.isFinite(Date.parse(item.createdAt)) &&
        typeof item.modifiedAt === "string" && Number.isFinite(Date.parse(item.modifiedAt));
}

const isProgramWithSource = item => isProgram(item) && typeof item.source === "string" && item.source.length <= 8192;
const invalidResponse = () => new RequestError("The server returned an invalid library response.");

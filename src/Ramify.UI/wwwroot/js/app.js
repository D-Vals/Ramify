import * as api from "./api.js";
import { diagnostics } from "./diagnostics.js";
import { bindExamples } from "./examples.js";
import { editor, isActive, readExecution, renderExecution, runButton, stepButton, stopButton } from "./execution.js";
import { hex, memoryView, parseAddress } from "./memory.js";
import { bindSavedPrograms } from "./saved-programs.js";
import { capacities, defaultCapacity, readSnapshot } from "./state.js";

const byId = id => document.getElementById(id);
const form = byId("allocation-form");
const size = byId("allocation-size");
const strategy = byId("allocation-strategy");
const capacity = byId("simulation-capacity");
const startButton = byId("start-simulation");
const refreshButton = byId("refresh-simulation");
const addressInput = byId("inspector-address");
const list = byId("allocation-list");
const status = byId("status-message");
const fields = byId("memory-inspector").querySelectorAll("dd");
const memory = memoryView(byId("memory-grid"), addressInput, fields, byId("cell-address"), byId("byte-display"));
const log = diagnostics(byId("console-output"), status, byId("clear-console"));
const strategyNames = ["First Fit", "Best Fit"];
const statistics = [
    ["memory-capacity", snapshot => snapshot.capacity],
    ["allocated-bytes", snapshot => snapshot.statistics.allocatedBytes],
    ["free-bytes", snapshot => snapshot.statistics.freeBytes],
    ["largest-free-block", snapshot => snapshot.statistics.largestFreeBlock],
    ["allocation-count", snapshot => snapshot.statistics.allocationCount]
];
let id = null;
let snapshot = null;
let pending = false;
let needsSync = false;
let execution = null;
let loadedSource = null;
let running = false;
let stopRequested = false;

function syncControls() {
    const locked = pending || needsSync || !id;
    const busy = isActive(execution);
    for (const control of form.elements) control.disabled = locked || busy;
    byId("reset-button").disabled = locked;
    for (const button of list.querySelectorAll("button")) button.disabled = locked || busy;
    runButton.disabled = stepButton.disabled = locked;
    stopButton.disabled = !id || !busy || needsSync || stopRequested || (pending && !running);
    addressInput.disabled = !snapshot;
    capacity.disabled = pending || needsSync;
    capacity.value = snapshot?.capacity ?? defaultCapacity;
    startButton.hidden = Boolean(id);
    startButton.disabled = pending;
    refreshButton.hidden = !needsSync;
    refreshButton.disabled = pending;
    strategy.value = snapshot?.strategy ?? 0;
}

function render(next) {
    snapshot = next;
    for (const [element, read] of statistics) byId(element).textContent = read(next);
    memory.render(next);
    const rows = next.allocations.map(allocation => {
        const row = document.createElement("tr");
        for (const value of [allocation.id, hex(allocation.start), allocation.allocatedSize]) {
            row.insertCell().textContent = value;
        }
        const button = document.createElement("button");
        button.type = "button";
        button.className = "btn btn-secondary";
        button.dataset.allocationId = allocation.id;
        button.textContent = "Free";
        button.setAttribute("aria-label", `Free allocation ${allocation.id}`);
        row.insertCell().append(button);
        return row;
    });
    list.replaceChildren(...rows);
}

async function run(action) {
    if (pending) return;
    pending = true;
    syncControls();
    status.textContent = "Working…";
    try {
        await action();
    } catch (error) {
        log("error", errorMessage(error));
    } finally {
        pending = false;
        syncControls();
    }
}

function errorMessage(error) {
    return error instanceof api.RequestError ? error.message : "The server returned an invalid simulation snapshot.";
}

function validated(raw, expectedCapacity) {
    const next = readSnapshot(raw);
    if (next.capacity !== expectedCapacity) throw new Error("Unexpected simulation capacity.");
    return next;
}

async function retire(session) {
    try {
        await api.close(session);
    } catch {
        try {
            await api.snapshot(session);
        } catch (error) {
            if (api.isMissing(error)) return;
        }
        log("warning", "Could not confirm removal of the previous session. It will expire after inactivity.");
    }
}

function start(requestedCapacity) {
    if (pending || needsSync || !capacities.includes(requestedCapacity)) return;
    if (id && requestedCapacity === snapshot.capacity) return;
    if (id && hasWork() && !confirm("Changing capacity discards the current simulation. Continue?")) {
        syncControls();
        return;
    }
    return run(async () => {
        const previous = id;
        try {
            await replaceSession(requestedCapacity);
        } catch (error) {
            log("error", errorMessage(error));
            if (previous && !(error instanceof api.RequestError &&
                error.status === 409 && error.code === "SIMULATION_LIMIT_REACHED")) {
                needsSync = true;
                await reconcile();
            }
            return;
        }
        log("success", previous ? `Capacity changed to ${requestedCapacity} bytes.` : `Simulation initialized with ${requestedCapacity} bytes.`);
        if (previous) await retire(previous);
    });
}

async function replaceSession(requestedCapacity) {
    const created = await api.create(requestedCapacity);
    let initial;
    try {
        initial = validated(created.snapshot, requestedCapacity);
    } catch (error) {
        await retire(created.simulationId);
        throw error;
    }
    id = created.simulationId;
    size.value = "";
    clearExecution();
    render(initial);
}

function expire(error) {
    id = null;
    needsSync = false;
    log("error", errorMessage(error));
}

async function reconcile() {
    try {
        acceptExecution(await api.execution(id));
        needsSync = false;
        log("info", "Simulation refreshed from the server.");
    } catch (error) {
        if (api.isMissing(error)) expire(error);
        else log("error", "Could not confirm the current state. Refresh the simulation before continuing.");
    }
}

function expectedFailure(error) {
    return error instanceof api.RequestError && error.body?.success === false &&
        (error.status === 409 && error.code === "INSUFFICIENT_MEMORY" ||
            error.status === 404 && error.code === "ALLOCATION_NOT_FOUND");
}

function operate(action, message, reset = false) {
    if (!id || needsSync || (!reset && isActive(execution))) return;
    return run(async () => {
        try {
            render(validated(await action(id), snapshot.capacity));
            if (reset) clearExecution();
            else if (execution?.executionId) {
                acceptExecution(await api.execution(id));
                memory.overlays([]);
            }
            log("success", message);
        } catch (error) {
            if (api.isMissing(error)) {
                expire(error);
                return;
            }
            log("error", errorMessage(error));
            if (expectedFailure(error)) {
                try {
                    render(validated(error.body.snapshot, snapshot.capacity));
                    return;
                } catch {
                    // A malformed failure response also needs reconciliation.
                }
            }
            needsSync = true;
            await reconcile();
        }
    });
}

function clearExecution() {
    execution = loadedSource = null;
    renderExecution(null, null);
}

function hasWork() {
    return Boolean(execution?.executionId) || snapshot.allocations.length > 0 || snapshot.bytes.some(byte => byte !== 0);
}

function acceptExecution(raw, rejected) {
    const next = readExecution(raw);
    const nextMemory = validated(next.memory, snapshot.capacity);
    if (execution?.executionId !== next.executionId) loadedSource = null;
    execution = next;
    render(nextMemory);
    memory.overlays(next.events);
    renderExecution(next, loadedSource, rejected);
    syncControls();
}

async function loadSource(source) {
    const result = await api.load(id, source);
    if (typeof result.accepted !== "boolean" || !Array.isArray(result.diagnostics) ||
        result.diagnostics.length > 16 || !result.diagnostics.every(item => item && typeof item.code === "string")) {
        throw new Error("Invalid load response.");
    }
    const next = readExecution(result.snapshot);
    if (result.accepted && next.status !== "Ready") throw new Error("Invalid loaded program state.");
    acceptExecution(next, result.accepted ? undefined : result.diagnostics);
    if (result.accepted) {
        loadedSource = source;
        renderExecution(execution, loadedSource);
    }
    return result.accepted;
}

async function commandOnce(command) {
    const executionId = execution.executionId;
    const next = readExecution(await api.execute(id, executionId, command));
    if (next.executionId !== executionId) throw new Error("Unexpected execution identity.");
    acceptExecution(next);
}

async function recoverCommand(error) {
    if (api.isMissing(error)) {
        expire(error);
        return;
    }
    log("error", errorMessage(error));
    needsSync = true;
    await reconcile();
}

function executeProgram(command) {
    if (!id || pending || needsSync) return;
    const source = editor.value;
    if (isActive(execution) && loadedSource !== null && source !== loadedSource) {
        log("warning", "Stop or reset before running different source.");
        return;
    }
    if (!isActive(execution) && hasWork() && !confirm("Starting a program resets this simulation. Continue?")) return;
    running = command === "run";
    stopRequested = false;
    return run(async () => {
        try {
            if (!isActive(execution) && !await loadSource(source)) {
                log("error", "Program rejected. See execution diagnostics.");
                return;
            }
            while (isActive(execution) && !stopRequested) {
                await commandOnce(command);
                if (command === "step") break;
            }
        } catch (error) {
            await recoverCommand(error);
        } finally {
            running = false;
        }
        if (stopRequested && id && !needsSync && isActive(execution)) await stopCurrent();
        if (id && !needsSync) status.textContent = `Execution ${execution.status.toLowerCase()}.`;
    });
}

async function stopCurrent() {
    try {
        await commandOnce("stop");
        log("info", "Execution stopped. Memory retained.");
    } catch (error) {
        await recoverCommand(error);
    } finally {
        stopRequested = false;
    }
}

function operationSnapshot(result) {
    if (result.success !== true || result.errorCode !== null) throw new Error("Invalid operation result");
    return result.snapshot;
}

form.addEventListener("submit", event => {
    event.preventDefault();
    if (pending || !id) return;
    const requestedSize = size.valueAsNumber;
    if (!Number.isInteger(requestedSize) || requestedSize < 1 || requestedSize > Number(size.max)) {
        log("warning", "Enter a positive whole number of bytes within the allowed range.");
        return;
    }
    operate(async session => operationSnapshot(await api.allocate(session, requestedSize)), `Allocated ${requestedSize} bytes.`);
});

list.addEventListener("click", event => {
    const button = event.target.closest("button[data-allocation-id]");
    const allocationId = button?.dataset.allocationId;
    if (!snapshot?.allocationsById.has(allocationId)) return;
    operate(async session => operationSnapshot(await api.release(session, allocationId)), `Freed allocation ${allocationId}.`);
});

strategy.addEventListener("change", () => {
    const next = Number(strategy.value);
    if (!["0", "1"].includes(strategy.value)) {
        log("warning", "Select First Fit or Best Fit.");
        syncControls();
        return;
    }
    operate(session => api.setStrategy(session, next), `Strategy changed to ${strategyNames[next]}.`);
});

byId("reset-button").addEventListener("click", () => operate(api.reset, "Simulation reset.", true));
runButton.addEventListener("click", () => executeProgram("run"));
stepButton.addEventListener("click", () => executeProgram("step"));
stopButton.addEventListener("click", () => {
    if (running) {
        stopRequested = true;
        syncControls();
    } else if (!pending && id && !needsSync && isActive(execution)) {
        run(stopCurrent);
    }
});
capacity.addEventListener("change", () => start(Number(capacity.value)));
startButton.addEventListener("click", () => start(Number(capacity.value)));
refreshButton.addEventListener("click", () => run(async () => {
    await reconcile();
    if (stopRequested && id && !needsSync && isActive(execution)) await stopCurrent();
}));

bindExamples(byId("examples"), byId("example-description"), editor);
bindSavedPrograms(editor);
for (const name of ["guide", "syntax"]) {
    const dialog = byId(name);
    const button = byId(name + "-button");
    button.addEventListener("click", () => dialog.showModal());
    dialog.addEventListener("close", () => button.focus());
}

addressInput.addEventListener("keydown", event => {
    if (event.key !== "Enter" || !snapshot) return;
    event.preventDefault();
    const address = parseAddress(addressInput.value, snapshot.capacity);
    if (address === null) {
        addressInput.setAttribute("aria-invalid", "true");
        log("warning", `Enter an address from 0 to ${snapshot.capacity - 1} (up to ${hex(snapshot.capacity - 1)}).`);
        return;
    }
    memory.select(address);
});
addressInput.addEventListener("input", () => addressInput.removeAttribute("aria-invalid"));

start(defaultCapacity);

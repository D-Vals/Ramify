const states = ["Idle", "Ready", "Paused", "Completed", "Faulted", "Stopped", "LimitReached"];
const byId = id => document.getElementById(id);
export const editor = byId("source-code");
export const runButton = byId("run-button");
export const stepButton = byId("step-button");
export const stopButton = byId("stop-button");

export const isActive = state => ["Ready", "Paused"].includes(state?.status);

export function readExecution(state) {
    const validId = typeof state?.executionId === "string" &&
        /^[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}$/i.test(state.executionId) && state.executionId.length === 36;
    if (!states.includes(state?.status) || (state.status === "Idle" ? state.executionId !== null : !validId) ||
        !Number.isInteger(state.statementsExecuted) || state.statementsExecuted < 0 || state.statementsExecuted > 96 ||
        !Array.isArray(state.variables) || state.variables.length > 64 ||
        !Array.isArray(state.output) || state.output.length > 64 ||
        !Array.isArray(state.diagnostics) || state.diagnostics.length > 16 ||
        !Array.isArray(state.events) || state.events.length > 64 ||
        !state.variables.every(item => item && typeof item.name === "string") ||
        !state.output.every(item => typeof item === "string") ||
        !state.diagnostics.every(item => item && typeof item.code === "string") ||
        !state.events.every(item => item && typeof item.kind === "string")) {
        throw new Error("Invalid execution response.");
    }
    return state;
}

function list(id, texts) {
    byId(id).replaceChildren(...texts.map(text => {
        const item = document.createElement("li");
        item.textContent = text;
        return item;
    }));
}

export function renderExecution(state, loadedSource, rejected) {
    const span = state?.nextStatement ?? state?.currentStatement;
    const position = Number.isInteger(span?.line) && Number.isInteger(span?.column)
        ? ` · Line ${span.line}, column ${span.column}` : "";
    byId("execution-position").textContent = state && state.status !== "Idle"
        ? `${state.status} · ${state.statementsExecuted} statements${position}`
        : "No program loaded.";
    if (span && editor.value === loadedSource && Number.isInteger(span.offset) && Number.isInteger(span.length) &&
        span.offset >= 0 && span.length >= 0 && span.offset + span.length <= editor.value.length) {
        editor.setSelectionRange(span.offset, span.offset + span.length);
    }
    list("execution-variables", (state?.variables ?? []).map(variable =>
        `${variable.type} ${variable.name} = ${variable.value ?? "uninitialized"}${variable.pointerState ? ` (${variable.pointerState})` : ""}`));
    byId("execution-output").textContent = (state?.output ?? []).join("\n");
    list("execution-diagnostics", (rejected ?? state?.diagnostics ?? []).map(item =>
        `${item.severity}: ${item.code} — ${item.message}${item.span ? ` (line ${item.span.line}, column ${item.span.column})` : ""}`));
    const events = (state?.events ?? []).map(item =>
        `${item.kind}${item.address === null ? "" : ` at address ${item.address}`}${item.length === null ? "" : `, ${item.length} bytes`}`);
    if (state?.eventsTruncated) events.push("Additional memory events were omitted.");
    list("execution-events", events);
}

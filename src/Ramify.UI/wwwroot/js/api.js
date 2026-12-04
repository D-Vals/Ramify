const endpoint = "/api/simulations";
const guid = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;
const messages = new Map([
    ["INSUFFICIENT_MEMORY", "No contiguous free block is large enough."],
    ["ALLOCATION_NOT_FOUND", "That allocation could not be found."],
    ["SIMULATION_NOT_FOUND", "This simulation is closed or no longer available."],
    ["SIMULATION_LIMIT_REACHED", "The server has reached its active simulation limit."],
    ["SAVED_PROGRAM_NOT_FOUND", "That saved program is no longer available."],
    ["SAVED_PROGRAM_LIMIT_REACHED", "The library has reached its saved-program limit."],
    ["SAVED_PROGRAM_STORE_UNAVAILABLE", "The saved-program library is temporarily unavailable."],
    ["INVALID_REQUEST", "The server rejected the request."],
    ["REQUEST_TAG_CONFLICT", "That request tag has already been used for a different command."],
    ["REQUEST_TOO_LARGE", "The program request is too large."],
    ["EXECUTION_ACTIVE", "Stop or reset the active program before changing memory manually."],
    ["EXECUTION_NOT_CURRENT", "The selected program is no longer current."],
    ["EXECUTION_NOT_RUNNABLE", "This program has already ended."],
    ["MUTATION_OUTCOME_UNKNOWN", "The server could not confirm the operation result."]
]);

export class RequestError extends Error {
    constructor(message, code, status, body) {
        super(message);
        this.code = code;
        this.status = status;
        this.body = body;
    }
}

async function request(path, method, data, root = endpoint) {
    const options = { method, mode: "same-origin", redirect: "error", cache: "no-store" };
    if (method !== "GET") options.headers = { "X-Ramify-Request-Id": crypto.randomUUID() };
    if (data !== undefined) {
        options.headers["Content-Type"] = "application/json";
        options.body = JSON.stringify(data);
    }
    let response;
    try {
        response = await fetch(root + path, options);
    } catch {
        throw new RequestError("Could not reach the simulation server.");
    }
    if (response.status === 204 && method === "DELETE") return;

    const body = await response.json().catch(() => null);
    if (!response.ok) {
        const code = body?.errorCode;
        throw new RequestError(messages.get(code) ?? "The simulation request failed.", code, response.status, body);
    }
    if (!body || typeof body !== "object") throw new RequestError("The server returned an invalid response.");
    return body;
}

export async function create(capacity) {
    const result = await request("", "POST", { capacity });
    if (typeof result.simulationId !== "string" || result.simulationId.length !== 36 || !guid.test(result.simulationId)) {
        throw new RequestError("The server returned an invalid simulation ID.");
    }
    return result;
}

export const snapshot = id => request(`/${id}`, "GET");
export const allocate = (id, requestedSize) => request(`/${id}/allocate`, "POST", { requestedSize });
export const release = (id, allocationId) => request(`/${id}/free`, "POST", { allocationId });
export const setStrategy = (id, strategy) => request(`/${id}/strategy`, "PUT", { strategy });
export const reset = id => request(`/${id}/reset`, "POST");
export const execution = id => request(`/${id}/execution`, "GET");
export const load = (id, source) => request(`/${id}/execution/load`, "POST", { source });
export function execute(id, executionId, command) {
    if (typeof executionId !== "string" || executionId.length !== 36 || !guid.test(executionId) ||
        !["run", "step", "stop"].includes(command)) throw new Error("Invalid execution command.");
    return request(`/${id}/execution/${executionId}/${command}`, "POST");
}
export async function close(id) {
    try {
        if (await request(`/${id}`, "DELETE") !== undefined) {
            throw new RequestError("The server did not confirm closure.");
        }
    } catch (error) {
        if (!isMissing(error)) throw error;
    }
}

export const isMissing = error => error instanceof RequestError && error.status === 404 &&
    error.code === "SIMULATION_NOT_FOUND";

export const savedPrograms = (method = "GET", id = "", data) => {
    if (id && (id.length !== 36 || !guid.test(id))) throw new RequestError("Invalid saved-program ID.");
    return request(id ? `/${id}` : "", method, data, "/api/saved-programs");
};

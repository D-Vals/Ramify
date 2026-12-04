export const hex = (value, digits = 4) => `0x${value.toString(16).toUpperCase().padStart(digits, "0")}`;

export function parseAddress(input, capacity) {
    const value = input.trim();
    if (!/^(?:[0-9]+|0x[0-9a-f]+)$/i.test(value)) return null;
    const address = Number(value);
    return Number.isInteger(address) && address < capacity ? address : null;
}

const isPrintable = value => value >= 0x20 && value <= 0x7E;

function asciiName(value) {
    if (value === 0) return "NUL";
    if (value === 0x20) return "space";
    return isPrintable(value) ? String.fromCharCode(value) : "nonprintable";
}

function displayByte(value, mode) {
    if (value === 0) return "";
    if (mode === "decimal") return String(value);
    if (mode === "hex") return hex(value, 2).slice(2);
    return isPrintable(value) ? String.fromCharCode(value) : ".";
}

function describe(snapshot, address, region, id) {
    const value = snapshot.bytes[address];
    const zone = region === "Heap" ? (id ? "Allocated heap" : "Free heap") : region;
    const allocation = id ? snapshot.allocationsById.get(id) : null;
    return [
        `${hex(address)} (${address})`,
        `${hex(value, 2)} (${value}) · ASCII ${asciiName(value)}`,
        zone,
        allocation ? `${id} · ${allocation.allocatedSize} bytes at ${hex(allocation.start)}` : "—"
    ];
}

export function memoryView(grid, addressInput, fields, addressLabel, byteDisplay) {
    const cells = [];
    const marked = new Set();
    const eventKinds = new Set(["Read", "Write", "Allocate", "Release", "Fault"]);
    let snapshot;
    let selected = null;
    let width = 0;
    let regions = [];
    let owners = [];

    function initialize(capacity) {
        if (width) grid.classList.remove(`grid-${width}`);
        width = Math.sqrt(capacity);
        grid.classList.add(`grid-${width}`);
        grid.setAttribute("aria-rowcount", width);
        grid.setAttribute("aria-colcount", width);
        cells.length = 0;
        if (selected >= capacity) selected = null;
        const fragment = document.createDocumentFragment();
        for (let row = 0; row < width; row++) {
            const line = document.createElement("div");
            line.className = "memory-row";
            line.setAttribute("role", "row");
            for (let col = 0; col < width; col++) {
                const address = row * width + col;
                const cell = document.createElement("div");
                cell.className = "memory-cell";
                cell.dataset.address = address;
                cell.title = hex(address);
                cell.setAttribute("role", "gridcell");
                cell.setAttribute("aria-selected", "false");
                cell.tabIndex = -1;
                cells.push({ cell });
                line.append(cell);
            }
            fragment.append(line);
        }
        grid.replaceChildren(fragment);
        if (selected === null) {
            cells[0].cell.tabIndex = 0;
            addressInput.value = "";
            addressInput.removeAttribute("aria-invalid");
        } else {
            select(selected);
        }
    }

    function inspect() {
        const values = selected !== null ? describe(snapshot, selected, regions[selected], owners[selected]) : [];
        fields.forEach((field, index) => { field.textContent = values[index] ?? "—"; });
    }

    function select(address, focus = false) {
        const previous = cells[selected ?? 0].cell;
        if (previous !== cells[address].cell) {
            previous.tabIndex = -1;
            previous.classList.remove("is-selected");
            previous.setAttribute("aria-selected", "false");
        }
        selected = address;
        const { cell } = cells[address];
        cell.tabIndex = 0;
        cell.classList.add("is-selected");
        cell.setAttribute("aria-selected", "true");
        addressInput.value = hex(address);
        addressInput.removeAttribute("aria-invalid");
        inspect();
        if (focus) cell.focus();
    }

    function render(next) {
        overlays([]);
        const capacity = next.capacity;
        snapshot = next;
        regions = new Array(capacity);
        owners = new Array(capacity).fill(null);
        for (const region of next.regions) regions.fill(region.type, region.start, region.start + region.length);
        for (const block of next.blocks) owners.fill(block.allocationId, block.start, block.start + block.length);
        if (cells.length !== capacity) initialize(capacity);
        for (let address = 0; address < capacity; address++) {
            const id = owners[address];
            const region = regions[address];
            const style = region === "Heap" ? (id ? "is-heap-allocated" : "is-heap-free") : `is-${region.toLowerCase()}`;
            updateCell(cells[address], style, next.bytes[address], id);
        }
        inspect();
    }

    function updateCell(entry, style, value, id) {
        if (entry.style === style && entry.value === value && entry.id === id) return;
        const { cell } = entry;
        if (entry.style && entry.style !== style) cell.classList.replace(entry.style, style);
        if (!entry.style) cell.classList.add(style);
        const address = Number(cell.dataset.address);
        const [, , zone] = describe(snapshot, address, regions[address], id);
        cell.setAttribute("aria-label", `Address ${hex(address)}, ${zone}, byte ${value}${id ? `, allocation ${id}` : ""}`);
        const changedByte = entry.value !== value;
        Object.assign(entry, { style, value, id });
        if (changedByte) updateByte(entry);
    }

    function updateByte(entry) {
        const text = displayByte(entry.value, grid.dataset.byteMode);
        if (!entry.content && text === "") return;
        if (!entry.content) {
            entry.content = document.createElement("span");
            entry.content.className = "memory-byte";
            entry.content.setAttribute("aria-hidden", "true");
            entry.cell.append(entry.content);
        }
        if (entry.content.textContent !== text) entry.content.textContent = text;
    }

    function overlays(events) {
        for (const cell of marked) delete cell.dataset.event;
        marked.clear();
        for (const event of events) {
            if (!eventKinds.has(event.kind) || typeof event.address !== "string" ||
                event.address.length === 0 || /[^0-9]/.test(event.address) ||
                !Number.isInteger(event.length) || event.length <= 0) continue;
            const address = Number(event.address);
            if (!Number.isSafeInteger(address) || address >= cells.length || event.length > cells.length - address) continue;
            for (let index = address; index < address + event.length; index++) {
                const { cell } = cells[index];
                cell.dataset.event = event.kind;
                marked.add(cell);
            }
        }
    }

    function showCellAddress(event) {
        const cell = event.target.closest(".memory-cell");
        if (cell) addressLabel.textContent = `Cell address ${cell.title}`;
    }

    grid.addEventListener("pointerover", showCellAddress);
    grid.addEventListener("focusin", showCellAddress);
    byteDisplay.addEventListener("change", () => {
        const mode = byteDisplay.value;
        if (!["ascii", "hex", "decimal"].includes(mode) || mode === grid.dataset.byteMode) return;
        grid.dataset.byteMode = mode;
        cells.forEach(updateByte);
    });
    grid.addEventListener("click", event => {
        const cell = event.target.closest(".memory-cell");
        if (cell) select(Number(cell.dataset.address), true);
    });
    grid.addEventListener("keydown", event => {
        const address = selected ?? 0;
        const column = address % width;
        const offsets = {
            ArrowLeft: column > 0 ? -1 : 0,
            ArrowRight: column < width - 1 ? 1 : 0,
            ArrowUp: address >= width ? -width : 0,
            ArrowDown: address < cells.length - width ? width : 0
        };
        if (!Object.hasOwn(offsets, event.key)) return;
        event.preventDefault();
        select(address + offsets[event.key], true);
    });

    return { render, select, overlays };
}

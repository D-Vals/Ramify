export const defaultCapacity = 4096;
export const capacities = [64, 256, 1024, defaultCapacity];
const regionNames = ["Reserved", "Static", "Heap", "Stack"];
const decimalId = value => typeof value === "string" && value.length > 0 &&
    value[0] !== "0" && !/[^0-9]/.test(value) &&
    (value.length < 20 || value.length === 20 && value <= "18446744073709551615");

function require(condition) {
    if (!condition) throw new Error("Invalid snapshot");
}

function validatePartition(ranges, start, end) {
    require(Array.isArray(ranges));
    for (const range of ranges) {
        require(range?.start === start && Number.isInteger(range.length) && range.length > 0);
        start += range.length;
        require(start <= end);
    }
    require(start === end);
}

export function readSnapshot(snapshot) {
    const capacity = snapshot?.capacity;
    require(capacities.includes(capacity) && typeof snapshot.bytes === "string");
    require(snapshot.bytes.length === Math.ceil(capacity / 3) * 4);
    const bytes = Uint8Array.from(atob(snapshot.bytes), character => character.charCodeAt(0));
    require(bytes.length === capacity && [0, 1].includes(snapshot.strategy));
    validatePartition(snapshot.regions, 0, capacity);
    require(snapshot.regions.length === regionNames.length &&
        snapshot.regions.every((region, index) => region.type === regionNames[index]));
    const heap = snapshot.regions[2];
    validatePartition(snapshot.blocks, heap.start, heap.start + heap.length);
    require(Array.isArray(snapshot.allocations));
    const allocations = new Map();
    for (const allocation of snapshot.allocations) {
        require(decimalId(allocation?.id) && !allocations.has(allocation.id));
        require(Number.isInteger(allocation.requestedSize) && allocation.requestedSize > 0 &&
            allocation.requestedSize === allocation.allocatedSize);
        allocations.set(allocation.id, allocation);
    }
    validateHeap(snapshot, heap, allocations);
    return { ...snapshot, bytes, allocationsById: allocations };
}

function validateHeap({ blocks, statistics }, heap, allocations) {
    const occupied = new Set();
    let free = 0;
    let largest = 0;
    for (const block of blocks) {
        if (block.allocationId === null) {
            free += block.length;
            largest = Math.max(largest, block.length);
        } else {
            const allocation = allocations.get(block.allocationId);
            require(allocation?.start === block.start && allocation.allocatedSize === block.length &&
                !occupied.has(block.allocationId));
            occupied.add(block.allocationId);
        }
    }
    require(occupied.size === allocations.size && statistics?.capacity === heap.length &&
        statistics.freeBytes === free && statistics.allocatedBytes === heap.length - free &&
        statistics.largestFreeBlock === largest && statistics.allocationCount === allocations.size);
}

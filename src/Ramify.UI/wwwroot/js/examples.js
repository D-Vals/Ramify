const examples = [
    ["Hello World and character encoding", "Prints Hello, World! and the ASCII code 65.",
        "char s[] = \"Hello, World!\";\nchar c = 'A';\nprint(s);\nprint(c + 0);"],
    ["Variables and pointers", "Writes through a pointer and prints 8.",
        "int n = 7;\nint* p = &n;\n*p = *p + 1;\nprint(n);"],
    ["Heap allocation and arrays", "Copies a Stack array into the Heap, prints AB, then frees it.",
        "char s[] = \"AB\";\nchar* p = malloc(3);\np[0] = s[0];\np[1] = s[1];\np[2] = '\\0';\nprint(p);\nfree(p);"],
    ["Memory retention after free", "Step through release and reuse. The raw byte R stays visible even when the new object is uninitialized.",
        "char* p = malloc(4);\np[0] = 'R';\nfree(p);\np = malloc(4);"],
    ["Use-after-free", "Reading through the stale pointer reports USE_AFTER_FREE.",
        "int* p = malloc(4);\n*p = 7;\nfree(p);\nprint(*p);"],
    ["Double free", "Releasing the same allocation twice reports DOUBLE_FREE.",
        "int* p = malloc(4);\nfree(p);\nfree(p);"],
    ["Buffer overflow", "Writing one element beyond the allocation reports ALLOCATION_BOUNDARY.",
        "int* p = malloc(4);\np[1] = 1;"],
    ["Uninitialized memory", "Reading without a prior write reports UNINITIALIZED_READ.",
        "int n;\nprint(n);"],
    ["External fragmentation", "Use 256 bytes. There are 96 free bytes, but the largest hole is 64 bytes. Requesting 80 warns with HEAP_EXHAUSTED.",
        "char* a = malloc(32);\nchar* b = malloc(32);\nchar* c = malloc(32);\nfree(a);\nfree(c);\na = malloc(80);"],
    ["Little-endian integers", "Inspect n in Hexadecimal mode. Its bytes are 04 03 02 01 in address order.",
        "int n = 16909060;\nprint(n);"]
];

export function bindExamples(select, description, editor) {
    let template = editor.value;
    let previous = select.value;
    examples.forEach(([name], index) => select.add(new Option(name, String(index + 1))));
    select.addEventListener("change", () => {
        const choice = examples[Number(select.value) - 1];
        if (!choice) return;
        if (editor.value !== template && !window.confirm("Replace your edited program with this example?")) {
            select.value = previous;
            return;
        }
        previous = select.value;
        template = editor.value = choice[2];
        description.textContent = choice[1];
    });
}

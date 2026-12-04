export function diagnostics(output, status, clear) {
    clear.addEventListener("click", () => output.replaceChildren());
    return (level, message) => {
        const follow = output.scrollHeight - output.scrollTop <= output.clientHeight + 2;
        const entry = document.createElement("div");
        entry.classList.add("log-entry", `log-${level}`);
        entry.textContent = `${level.toUpperCase()}: ${message}`;
        output.append(entry);
        if (output.childElementCount > 200) output.firstElementChild.remove();
        if (follow) output.scrollTop = output.scrollHeight;
        status.textContent = message;
    };
}

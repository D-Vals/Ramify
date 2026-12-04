# WEB-002 — Laboratory workspace

- **Status** — Approved
- **Layer** — Presentation
- **Dependencies** — WEB-001, RAM-007, RAM-008

## Objective

Give students an editable code example alongside the memory map and a guide to the existing simulation controls. This specification supersedes the hidden editor and explicit Close control in WEB-001.

## Workspace

- Rename the existing Source editor section to **Code editor**. Make its native textarea visible and editable, with an associated label and the existing monospace font. Keep Run, Step and Stop disabled. Explain next to the controls that execution requires interpreter support.
- Prepopulate the textarea once on page load with the example below. Preserve all edits during simulation reset, capacity changes, and session recovery within the open page.
- On desktop, place the code editor alongside the memory map. On narrow viewports, stack the sections. Preserve a logical reading and keyboard focus order and keep any horizontal grid scrolling inside the memory map.
- Preserve the existing statistics layout, allocation controls, inspector, active allocation table and console. Add the capacity selector and session recovery behavior specified in RAM-008.

```c
static int lessons = 1;

int main(void)
{
    int samples[3] = {4, 8, 15};
    return samples[0] + lessons;
}
```
and 
// Allocate memory
int* numbers = malloc(16);

// Write values
numbers[0] = 42;
numbers[1] = 25;

// Release memory
free(numbers);
## Navigation and guide

- Keep the Ramify logo. Replace the Close button with a semantic navigation area containing a **Laboratory** link to the primary workspace, a **Guide** button, and a non-interactive **Student** label.
- Open the guide as a labeled native dialog. Provide a visible close control, support Escape, and return focus to Guide when it closes. Keep the guide readable at narrow widths and reachable using the keyboard.
- Explain the Reserved, Static, Heap and Stack regions, including that the allocation controls operate on the Heap. Explain First Fit as choosing the first suitable free block in address order, and Best Fit as choosing the smallest suitable free block with ties resolved by lowest address.
- Explain that free space can be split across holes and that an allocation requires a contiguous block. Cover allocation, release, strategy selection, reset, capacity changes, address inspection, and the console. The code example does not execute or alter simulated memory.
- Remove the old Close control and its event handler and DOM references. Retain the backend DELETE endpoint and JavaScript deletion function for replacement-session cleanup.

## Styling and security

- Preserve the visual identity, existing identifiers for retained controls, and the authoritative `colors.css` and `properties.css` tokens. Change `style.css` only where the layout, navigation, dialog, or accessibility requires it.
- Use native HTML, CSS and vanilla ES modules. Preserve same-origin requests and the existing CSP. Use safe DOM APIs, keep source text in page memory, and keep it out of requests and logs.
- Preserve visible focus, appropriate contrast, reduced-motion support, and keyboard access to the controls and memory map.

## Acceptance and verification

1. The workspace loads through ASP.NET Core. Laboratory moves to the workspace, the guide is usable with keyboard and pointer, and Student has no account action.
2. The code editor is editable and the example appears on page load. Run, Step and Stop remain disabled. Editing and navigation issue no execution requests.
3. The editor and grid appear alongside each other on desktop and stack on a narrow viewport. All existing simulator controls and statistics remain usable.
4. Reset and successful or failed capacity changes preserve edited code. The old Close control and its JavaScript references are absent. Session cleanup still uses DELETE.
5. Browser verification covers keyboard focus, the dialog, contrast, responsive layout and existing simulator interactions. Report any physical-device or assistive-technology checks that require manual verification. Complete the frontend security audit and run the solution build and all test suites with RAM-008.

## Out of scope

Interpreter execution, source persistence, authentication, accounts, new allocation strategies, and statistics redesign.

## Public contracts

WEB-002 requires no new public backend contract. RAM-008 proposes the additive session creation and request contracts used by the capacity selector.

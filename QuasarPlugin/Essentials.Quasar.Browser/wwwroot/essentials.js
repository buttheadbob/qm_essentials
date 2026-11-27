// Small browser helpers the page cannot reach through Blazor's IJSRuntime alone.
// The module is loaded from the plugin's static assets, never from the host page.

export function captureActiveElement() {
    return document.activeElement;
}

export function focusElement(element) {
    if (element && typeof element.focus === "function") {
        element.focus();
    }
}

export function scrollToSection(id) {
    const element = document.getElementById(id);
    if (element) {
        element.scrollIntoView({ behavior: "smooth", block: "start" });
    }
}

export function trapDialogFocus(element) {
    if (!element) {
        return;
    }

    if (element.__essentialsTrap) {
        element.removeEventListener("keydown", element.__essentialsTrap);
    }

    element.__essentialsTrap = function (event) {
        if (event.key !== "Tab") {
            return;
        }

        const focusable = Array.from(
            element.querySelectorAll(
                'button:not([disabled]), [href], input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
            )
        ).filter((item) => item.offsetParent !== null);
        if (focusable.length === 0) {
            event.preventDefault();
            return;
        }

        const first = focusable[0];
        const last = focusable[focusable.length - 1];
        if (event.shiftKey && document.activeElement === first) {
            event.preventDefault();
            last.focus();
        } else if (!event.shiftKey && document.activeElement === last) {
            event.preventDefault();
            first.focus();
        }
    };

    element.addEventListener("keydown", element.__essentialsTrap);
}

export function setBeforeUnload(enabled) {
    const key = "__essentialsBeforeUnload";
    if (enabled) {
        if (!window[key]) {
            window[key] = function (event) {
                event.preventDefault();
                event.returnValue = "";
                return "";
            };
        }
        window.addEventListener("beforeunload", window[key]);
    } else if (window[key]) {
        window.removeEventListener("beforeunload", window[key]);
    }
}

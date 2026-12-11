// Opens a dialog of the admin UIs as a modal dialog: the dialog takes the focus, and the page under it is inert (I-8).
export function showModal(dialog) {
    if (dialog && !dialog.open) {
        dialog.showModal();
    }
}

// Clicks the first button on the bottom left of a dialog, for example Cancel, so Escape closes the dialog as that button does (I-8).
export function clickCancel(dialog) {
    dialog?.querySelector('[data-actions-start] button:not(:disabled)')?.click();
}

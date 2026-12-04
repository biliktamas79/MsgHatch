// Keeps the scroll of the highlighted layer in step with its text area (D252).
export function syncScroll(input, layer) {
    if (!input || !layer) {
        return;
    }

    input.addEventListener('scroll', () => sync(input, layer));
    sync(input, layer);
}

// Gives the layer the scroll of the text area, also after a render that changes the text of the layer (I-6).
export function sync(input, layer) {
    if (!input || !layer) {
        return;
    }

    layer.scrollTop = input.scrollTop;
    layer.scrollLeft = input.scrollLeft;
}

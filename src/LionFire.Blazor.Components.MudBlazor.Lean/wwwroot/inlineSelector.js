// Sliding selection-highlight for InlineSelector.
//
// The component renders its options as MudButtons in a flex row. To make the
// highlight animate its POSITION and SIZE between selections (rather than the
// fill teleporting from one button to the next), an absolutely-positioned
// indicator element is parked over the selected button. CSS transitions on
// left/top/width/height/opacity do the 0.2s slide; this module just measures the
// selected button and writes those four numbers onto the indicator.
//
// Measurements use offsetLeft/Top/Width/Height, which are relative to the
// nearest positioned ancestor — the items container is given position:relative,
// so the indicator (also a child of that container) shares the same coordinate
// space. A ResizeObserver re-places the indicator when the row reflows (window
// resize, late-loading items, font swaps, wrapping).

const observers = new WeakMap(); // container -> { resize, mutation }

export function init(container, indicator) {
    if (!container || !indicator) return;
    place(container, indicator, false);
    if (observers.has(container)) return;

    const entry = {};
    if (typeof ResizeObserver !== 'undefined') {
        entry.resize = new ResizeObserver(() => place(container, indicator, true));
        entry.resize.observe(container);
    }
    // The selected button is whichever carries .inline-selector-item-selected, and Blazor can move that
    // class in a render batch that lands after the one init/update were sent for (a parent restoring its
    // saved selection right after first render does exactly that), at which point the server-side
    // "already placed" bookkeeping believes the highlight is current and sends no update. Following the
    // DOM class itself keeps the highlight on the selected button whatever order those calls arrive in.
    // place() only writes style, which this observer does not watch, so it cannot re-trigger itself.
    if (typeof MutationObserver !== 'undefined') {
        entry.mutation = new MutationObserver(() => place(container, indicator, true));
        entry.mutation.observe(container, { subtree: true, childList: true, attributes: true, attributeFilter: ['class'] });
    }
    observers.set(container, entry);
}

export function update(container, indicator) {
    place(container, indicator, true);
}

function place(container, indicator, animate) {
    if (!container || !indicator) return;
    const sel = container.querySelector('.inline-selector-item-selected');
    if (!sel) { indicator.style.opacity = '0'; return; }

    const apply = () => {
        indicator.style.left = sel.offsetLeft + 'px';
        indicator.style.top = sel.offsetTop + 'px';
        indicator.style.width = sel.offsetWidth + 'px';
        indicator.style.height = sel.offsetHeight + 'px';
        indicator.style.opacity = '1';
    };

    if (animate) {
        apply();
    } else {
        // First placement (and post-reflow): snap into position without sliding
        // in from the top-left corner. Briefly suspend the transition, then flush.
        const prev = indicator.style.transition;
        indicator.style.transition = 'none';
        apply();
        void indicator.offsetWidth; // force reflow so the snap is committed
        indicator.style.transition = prev;
    }
}

export function dispose(container) {
    const entry = observers.get(container);
    if (entry) {
        entry.resize?.disconnect();
        entry.mutation?.disconnect();
        observers.delete(container);
    }
}

// Bringing the section a link names into view (`#targets`, lib/pageLink.ts). The browser's own way does not work here:
// it looks for the section once, as the document loads, when the page has not read anything yet; and what loads above
// the section afterwards pushes it back out of view.

/** How long the section is waited for, and then held in view while the page around it settles. */
const HELD_FOR_MS = 20_000;

/** How long the section is lit up: as long as the stylesheet's animation of it. */
const LIT_FOR_MS = 2_600;

/** The room left between the section and the top of the box it scrolls in, besides the scroll margin it asks for. */
const CLEAR_OF_TOP_PX = 16;

/** What the person does that says the page is theirs from here on. */
const TAKEN_OVER = ["wheel", "touchstart", "pointerdown", "keydown"] as const;

/** The mark on a section that a link opened, which the stylesheet lights up. */
const ARRIVED = "data-section-arrived";

/** The card or section a link to `id` opens: what stands around the mark its heading carries (components/SectionLink.tsx). */
function sectionOf(id: string): HTMLElement | null {
  const mark = document.querySelector<HTMLElement>(`[data-section-link="${CSS.escape(id)}"]`);
  return mark === null
    ? null
    : mark.closest<HTMLElement>("[data-page-section], [data-slot=card], section") ?? mark.parentElement;
}

/**
 * The boxes a person can scroll to reach `element`, the nearest first. The frame around the page clips what it holds and
 * is never scrolled, which `scrollIntoView` would do to it.
 */
function scrollersOf(element: HTMLElement): HTMLElement[] {
  const boxes: HTMLElement[] = [];
  for (let box = element.parentElement; box !== null; box = box.parentElement) {
    if (/(auto|scroll)/.test(getComputedStyle(box).overflowY)) {
      boxes.push(box);
    }
  }

  return boxes;
}

/** Scrolls `element` to the top of each box, as far as the box goes. */
function bringToTop(element: HTMLElement, boxes: readonly HTMLElement[]): void {
  // A page with a header that stays in view gives its sections a scroll margin of the header's height.
  const clear = CLEAR_OF_TOP_PX + (Number.parseFloat(getComputedStyle(element).scrollMarginTop) || 0);
  for (const box of boxes) {
    const off = element.getBoundingClientRect().top - box.getBoundingClientRect().top - clear;
    if (Math.abs(off) >= 1) {
      box.scrollTo({ top: box.scrollTop + off, behavior: "instant" });
    }
  }
}

/** The mark on a section made to take the focus, which shows none of its own. */
const TARGET = "data-section-target";

function lightUp(element: HTMLElement): void {
  element.setAttribute(ARRIVED, "");
  setTimeout(() => element.removeAttribute(ARRIVED), LIT_FOR_MS);
}

/**
 * Brings section `id` to the top of the page and lights it up, as soon as the page shows it, and keeps it there while
 * the page around it loads. It ends when the person scrolls, clicks or types, when the time is up, or when the function
 * it answers is called.
 */
export function arriveAtSection(id: string): () => void {
  let section: HTMLElement | null = null;
  let boxes: HTMLElement[] = [];
  let frame = 0;

  const settle = () => {
    frame = 0;
    const found = sectionOf(id);
    if (found === null) {
      return;
    }

    if (found !== section) {
      // First seen, or drawn anew once its data came: a page may show a placeholder of the card before the card.
      section = found;
      boxes = scrollersOf(section);
      lightUp(section);
      if (document.activeElement === null || document.activeElement === document.body) {
        // Where the keyboard and a screen reader go on from, as after any link within a page.
        if (!section.hasAttribute("tabindex")) {
          section.tabIndex = -1;
          section.setAttribute(TARGET, "");
        }

        section.focus({ preventScroll: true });
      }

      resized.disconnect();
      for (const box of boxes) {
        for (const child of [box, ...box.children]) {
          resized.observe(child);
        }
      }
    }

    bringToTop(section, boxes);
  };
  const soon = () => {
    if (frame === 0) {
      frame = requestAnimationFrame(settle);
    }
  };

  const resized = new ResizeObserver(soon);
  const drawn = new MutationObserver(() => {
    // Once the section is there, only its being drawn anew matters here; what moves it is seen as a change of size.
    if (section === null || !section.isConnected || sectionOf(id) !== section) {
      soon();
    }
  });

  const end = () => {
    cancelAnimationFrame(frame);
    clearTimeout(timer);
    resized.disconnect();
    drawn.disconnect();
    for (const event of TAKEN_OVER) {
      window.removeEventListener(event, end, true);
    }
  };
  const timer = setTimeout(end, HELD_FOR_MS);
  for (const event of TAKEN_OVER) {
    window.addEventListener(event, end, { capture: true, passive: true });
  }

  drawn.observe(document.body, { childList: true, subtree: true });
  soon();
  return end;
}

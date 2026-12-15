import { useEffect } from "react";

// Every route gets the same static index.html; Google indexes the page after running
// this, so each indexable page sets its own title, description and canonical here,
// and not-found / search pages set noindex.

interface PageMeta {
  title?: string;
  description?: string;
  /** Site path of the page's one canonical URL, e.g. "/boards/{id}". Ignored with noindex. */
  canonical?: string;
  noindex?: boolean;
}

const MAX_DESCRIPTION = 160;

export const DEFAULT_TITLE =
  "excboards — draw, share and collaborate on Excalidraw boards";
export const DEFAULT_DESCRIPTION =
  "excboards is a free place to create hand-drawn style diagrams and sketches on Excalidraw boards. Draw together with friends in real time, publish and tag your boards, discover boards from other users, and join the shared monthly World board that anyone can draw on.";

function descriptionMeta() {
  return document.querySelector<HTMLMetaElement>('meta[name="description"]');
}

export function clampDescription(text: string) {
  const flat = text.replace(/\s+/g, " ").trim();
  return flat.length > MAX_DESCRIPTION
    ? `${flat.slice(0, MAX_DESCRIPTION - 1).trimEnd()}…`
    : flat;
}

/** "November 2026" */
export function formatMonth(date: Date) {
  return date.toLocaleDateString("en-US", {
    month: "long",
    year: "numeric",
    timeZone: "UTC",
  });
}

export function usePageMeta({
  title,
  description,
  canonical,
  noindex = false,
}: PageMeta) {
  useEffect(() => {
    const meta = descriptionMeta();
    document.title = title ?? DEFAULT_TITLE;
    if (meta) {
      meta.content = description
        ? clampDescription(description)
        : DEFAULT_DESCRIPTION;
    }

    let robots: HTMLMetaElement | null = null;
    if (noindex) {
      robots = document.createElement("meta");
      robots.name = "robots";
      robots.content = "noindex";
      document.head.appendChild(robots);
    }

    let link: HTMLLinkElement | null = null;
    if (canonical && !noindex) {
      link = document.createElement("link");
      link.rel = "canonical";
      link.href = new URL(canonical, window.location.origin).href;
      document.head.appendChild(link);
    }

    return () => {
      document.title = DEFAULT_TITLE;
      if (meta) meta.content = DEFAULT_DESCRIPTION;
      robots?.remove();
      link?.remove();
    };
  }, [title, description, canonical, noindex]);
}

import { useEffect } from 'react';
import { summary } from './format';

const site = 'Marketplace';

const meta = (selector: string) => document.querySelector<HTMLMetaElement>(selector);
// The description written in index.html, read once when first needed.
let defaultDescription: string | undefined;
const defaults = {
  get description() {
    return (defaultDescription ??= meta('meta[name="description"]')?.content ?? '');
  },
};

// Sets what the browser tab, history, bookmarks, screen readers and link previews show for the page
// being displayed: "Oak table · Marketplace" plus a short description (an ad's own text, for example).
// Without a title (still loading) it is the site's name and default description.
export function usePageTitle(title?: string | null, description?: string | null) {
  useEffect(() => {
    apply(
      title ? `${title} · ${site}` : defaultTitle,
      description ? summary(description) : defaults.description,
    );
    return () => apply(defaultTitle, defaults.description);
  }, [title, description]);
}

const defaultTitle = `${site} · buy and sell second-hand near you`;

function apply(title: string, description: string) {
  document.title = title;
  meta('meta[property="og:title"]')?.setAttribute('content', title);
  meta('meta[name="description"]')?.setAttribute('content', description);
  meta('meta[property="og:description"]')?.setAttribute('content', description);
}

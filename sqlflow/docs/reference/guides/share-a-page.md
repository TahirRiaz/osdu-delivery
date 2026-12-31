---
id: guide-share-a-page
title: "Sharing a page: links that say what they open, down to the tab and the card"
type: guide
summary: "Copying a link to a page or one card on it, what it is called where it is pasted, what its address keeps, and what the card a chat draws for it says."
keywords:
  - share a link
  - copy link
  - link to a tab
  - link to a card
  - link to a section
  - page title
  - link preview
  - Teams preview
  - open graph
  - deep link
related:
  - guide-deployment
  - concept-authentication-and-identity
  - guide-lineage-graph
sourceRefs:
  - gui/src/components/CopyLinkButton.tsx
  - gui/src/components/SectionLink.tsx
  - gui/src/components/copyLink.ts
  - gui/src/components/useCopyLink.ts
  - gui/src/hooks/useAddressTab.ts
  - gui/src/hooks/useRememberedAddressTab.ts
  - gui/src/layout/SectionArrival.tsx
  - gui/src/layout/addressCard.ts
  - gui/src/layout/arriveAtSection.ts
  - gui/src/layout/workbench/TabsContext.tsx
  - gui/src/lib/linkCard.ts
  - gui/src/lib/pageAbout.ts
  - gui/src/lib/pageLink.ts
  - gui/src/lib/pageTitle.ts
  - gui/docker/link-card.mjs
  - gui/docker/link-previews.json
  - gui/docker/link-previews.mjs
  - gui/nginx.conf
  - gui/unit/linkCard.test.ts
  - gui/unit/linkPreviews.test.ts
  - gui/unit/pageAbout.test.ts
  - gui/unit/pageLink.test.ts
---

# Sharing a page

Every page of the GUI has an address of its own, and a link to it opens what its sender saw. Whoever opens it signs in
first if they have to, and lands on the same page, tab and card.

## Copy the link

- **The page**: the link sign beside the page's title.
- **One card on it**: the link sign that comes up in the card's heading while the pointer is over the card (always there on
  a touch screen).
- **A page in another tab of the workbench**: right-click its tab, **Copy Link**.

Pasted into a chat, a mail or a document the link reads as the page's name, `orders_ods · Runs · SQLFlow`; pasted into an
address bar or a terminal it is the address. The clipboard is a browser's to refuse, and is missing on a page served
without https: the GUI then says so, and the address bar holds the link.

A page is called what it shows first, then its open tab, then the product. The browser's tab, its history and its
bookmarks say the same, and so does an address copied from the address bar in a browser that pastes it with the page's
title.

## What an address keeps

| Part | Example | What it opens |
| --- | --- | --- |
| The path | `/pipelines/<id>` | The page |
| `tab` | `?tab=runs` | The tab the page was on. Picking a tab replaces the address, so the browser's Back leaves the page |
| The page's own parameters | `?q=orders` on **Search** | What the page was asked for: a search, a trace on the lineage graph, a report's filters |
| `title` and `about` | `title=orders_ods+·+Runs` | Nothing: they are what a [chat's card](#the-card-a-chat-shows) says of the page, kept up with it |
| `#` and a card's name | `#recent-runs` | The page scrolled to the card, which is ringed for a moment. It stays in view while what is above it loads, until the reader scrolls, clicks or types |

The filters picked over a list a person comes back to, such as **Runs** and **Pipelines**, are kept for that person in
their browser and are not in the address, except where the page was opened on a link that sets one
(`/pipelines?lifecycle=development`).

## The card a chat shows

Teams, Slack, Outlook and others draw a card for a link: a heading, and a line under it. Both say what this link shows:

> **orders_ods · Runs**
> Ingestion flow that loads ods.Orders, project sales

- The heading is what the page is called, with the open tab, or the card a link points at.
- The line says what the page is for, and first what it was narrowed to: a search, a status, a table picked on the
  lineage graph. It says only what stays true: how a run ended, but not that one is running, and no count that still
  grows. It never says a server, a connection or a path.
- There is no picture and no slogan: a chat full of links is not a chat full of the same card.

Whatever draws a card fetches the page without signing in, and the web server looks nothing up for it. The page writes
both into its own address instead, as `title` and `about`, after everything the page itself reads there, so an address
copied from the address bar has them as one copied with the link sign does. Change them and the card says something else;
the page opened is the same. An address without them, one typed by hand or kept from before, is told by its sort of page
(**Pipeline**, with what a pipeline's page shows).

**A link therefore says the page's name to whoever it is sent to,** signed in or not, and so do a browser's history and a
proxy's log. Cut `title` and `about` off a link whose name is not for its reader: it opens the same page.

- The GUI's web server puts them in the document, so a card shows for a GUI deployed from the image and reachable by the
  service that draws it. One reachable from a private network alone, or run on a laptop, gets no card; its links still
  read as the page's name.
- What an address says is anyone's to write. The server cuts it to 120 and 240 characters, drops characters that are not
  seen, says nothing that holds a web address, and escapes the rest; and only for the pages of its list, never for the
  sign-in page.
- Whether a chat shows cards at all is its administrator's setting (in Teams, URL previews in the messaging policy), and
  a chat keeps a card it has drawn for a while after the page changes.

## Adding a page

A page added to the GUI is listed in `gui/docker/link-previews.json` with its title and what it is for (`about`), which the
image's build turns into the web server's settings; a unit test holds the list to the router's pages and the menu's names.
A page read in a scope its address names, such as a region, names that parameter in `within`, and the line then ends with
it. A module's build passes a list of its own to the same tool, after this one:

```bash
node docker/link-previews.mjs dist/index.html <folder to write to> docker/link-previews.json <the module's list>
```

A page of one thing says what the thing is for with `useTabAbout`, in a few words that stay true, and what it is narrowed
to goes before that with `useOpenAbout`. `gui/src/lib/pageAbout.ts` holds the sentences SQLFlow's own pages say.

A page's strip of tabs is kept in the address by `useAddressTab`, or by `useRememberedAddressTab` where the page also comes
back on the tab a person last picked. A card is given a link by wrapping its heading in `SectionLink`, with a name no
other section of the page has. The name is kept once it is out: links people have sent hold it.

---
id: guide-share-a-page
title: "Sharing a page: links that say what they open, down to the tab and the card"
type: guide
summary: "Copying a link to a page or to one card on it, what the link is called where it is pasted, what its address keeps, and the card a chat shows for it."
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
  - gui/src/layout/arriveAtSection.ts
  - gui/src/layout/workbench/TabsContext.tsx
  - gui/src/lib/pageLink.ts
  - gui/src/lib/pageTitle.ts
  - gui/docker/link-previews.json
  - gui/docker/link-previews.mjs
  - gui/nginx.conf
  - gui/unit/linkPreviews.test.ts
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
| `#` and a card's name | `#recent-runs` | The page scrolled to the card, which is ringed for a moment. It stays in view while what is above it loads, until the reader scrolls, clicks or types |

The filters picked over a list a person comes back to, such as **Runs** and **Pipelines**, are kept for that person in
their browser and are not in the address, except where the page was opened on a link that sets one
(`/pipelines?lifecycle=development`).

## The card a chat shows

Teams, Slack, Outlook and others show a card for a link: the page's sort and the product (`Pipeline · SQLFlow`), the
product's picture and one line of what it does. The card never names the flow, the table or anything else the page holds:
whatever draws it fetches the page without signing in, and what a page holds is only for those who have.

- The GUI's web server answers it, so it shows for a GUI deployed from the image and reachable by the service that draws
  the card. One reachable from a private network alone, or run on a laptop, gets no card; its links still read as the
  page's name.
- The picture's address is the one the request came to: the host the ingress passes on, and `https` when it says so in
  `X-Forwarded-Proto`.
- Whether a chat shows cards at all is its administrator's setting (in Teams, URL previews in the messaging policy), and
  a chat keeps a card it has drawn for a while after the page changes.

## Adding a page

A page added to the GUI is listed with its title in `gui/docker/link-previews.json`, which the image's build turns into the
web server's settings; a unit test holds the list to the router's pages and the menu's names. A module's build passes a
list of its own to the same tool, after this one:

```bash
node docker/link-previews.mjs dist/index.html <folder to write to> docker/link-previews.json <the module's list>
```

A page's strip of tabs is kept in the address by `useAddressTab`, or by `useRememberedAddressTab` where the page also comes
back on the tab a person last picked. A card is given a link by wrapping its heading in `SectionLink`, with a name no
other section of the page has. The name is kept once it is out: links people have sent hold it.

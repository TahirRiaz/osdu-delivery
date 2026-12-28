import type { ReactNode } from "react";
import { SectionLink } from "./SectionLink";

/**
 * A section of the home page (DESIGN.md 12) under its heading, with what it is as of, or the way into its area, on the
 * right. SQLFlow's own sections and the ones a module adds (`HomeContribution.sections`) are all set in it, so the page
 * reads as one. `id` and `name` are what a link straight to the section names it by (SectionLink).
 */
export function HomeSection({ id, name, title, aside, testId, children }: {
  id: string;
  name: string;
  title: ReactNode;
  aside?: ReactNode;
  testId: string;
  children: ReactNode;
}) {
  return (
    <section className="flex flex-col gap-3" data-testid={testId}>
      <div className="flex min-h-7 flex-wrap items-center justify-between gap-x-3 gap-y-1">
        <SectionLink id={id} name={name}>
          <h2 className="flex items-center gap-2 text-base font-medium">{title}</h2>
        </SectionLink>
        {aside}
      </div>
      {children}
    </section>
  );
}

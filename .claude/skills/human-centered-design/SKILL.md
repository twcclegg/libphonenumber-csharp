---
name: human-centered-design
description: Human-centred design for the Blazor demo site and the docs site around it — clear next steps, short plain copy, consistent names, accessible controls and useful recovery. Use when adding or changing a demo page, flow, control or user-facing copy under csharp/PhoneNumbers.Demo or docfx/, when deciding whether a demo feature is worth having, and when reviewing that work. Internal changes with no effect on the visitor's experience do not need a design review.
---

# Human-centred design

People arrive at the demo to do different things: check why one number fails to
validate, see what the library returns before installing it, copy the C# call
that produced a result, or pull the numbers out of a block of text. Many land
directly on a feature page from a shared link, an issue or a search result, on
a phone, without having seen the rest of the site. Design around their
immediate task. Keep the site's visual identity without making people learn its
structure before they can use it.

Adapted from `personal-website`'s `human-centered-design` skill.

## The rules

1. **Start from the person and the moment.** Identify who is using the feature,
   what they want to do now and what completion looks like. Here that is mostly
   a .NET developer evaluating or debugging the library: completion is "I know
   what the library says about my number, and which call says it". Use evidence
   from the request and existing flow; treat unverified assumptions as
   assumptions.
2. **One clear next step.** Give each task or state a clear primary action.
   Keep secondary actions quieter and optional settings out of the main path.
   A page that answers as you type does not need an invented button. Put
   supporting promotion and explanations after the main task.
3. **Short, plain words.** Aim for 2–5 word labels and titles, buttons starting
   with a specific verb, and one short sentence of help. These are editing
   targets, not limits that justify ambiguity. Use the visitor's words:
   "Find numbers", "Copy link", "Try an example". Library names (`E164`,
   `IsPossibleNumber`, `PhoneNumberType`) are the visitor's words when they
   are what the visitor will type into their own code — show them as code, next
   to the plain-language result, not instead of it.
4. **Say it once.** Do not repeat a heading, selected value or button label in
   nearby descriptions. Keep accessible names and instructions where needed;
   removing visual repetition must not remove context for assistive technology.
5. **Same thing, same name.** Match the sidebar, page headers, the home page's
   feature cards, controls and results. Page names and descriptions come from
   the page table in `Layout/MainLayout.razor`, which the docs sidebar
   (`docfx/template/layout/_master.tmpl`) must match. A library concept keeps
   the library's name everywhere it appears.
6. **Show, then tell.** Prefer a clear control and visible state to a paragraph
   explaining them. Add help where a choice is unfamiliar or consequential —
   the default region is the usual one: it changes how a national number
   parses. A disabled action needs an accessible explanation.
7. **Good defaults, no forced choices.** Every page works on first load with a
   sensible example already filled in and already answered. Preserve the number
   and region across pages and in the URL (`UrlState.cs`) so a link reproduces
   what its sender saw.
8. **Feedback that helps people continue.** Cover empty, success and error
   states. Say what happened and give a useful next step when one exists.
   Distinguish "the library has no data for this number" from "this is not a
   number", and "no numbers found" from "nothing to search". A
   `NumberParseException` is shown inline in plain words; any other exception
   is a bug and must not be dressed up as a result.
9. **Accessible is part of usable.** Support keyboard and touch, visible focus,
   semantic controls with names, phone widths, both themes and reduced motion.
   Do not convey meaning through colour alone. The `changing-demo-ui` skill
   holds the mechanics (BEM, icons, WCAG AA, the axe audit) and what a demo
   test should assert.

## Is this feature worth showing?

The demo exists to show what the library does. Before adding or keeping a
feature, check it against that:

- It exercises a real public API of `libphonenumber-csharp` (or the extensions
  package) and shows what that API returned — not a re-implementation of it.
- A developer could reproduce the result in their own code from what is on the
  page: the call is named, linked to the API reference, or shown as a snippet.
- It answers a question people actually bring (the README, the issue tracker
  and upstream's own demo are the evidence), not one invented to fill a page.
- It does not duplicate another page. One concept, one home; link instead.

## Reviewing a change

Before calling applicable feature work done, walk through the main task in a
local browser at phone and desktop widths, in both themes (the
`changing-demo-ui` skill has the preview loop).

- [ ] Can someone arriving at this URL understand and complete the main task?
- [ ] Does the main task come before supporting content and optional choices?
- [ ] Can any copy be shortened or removed without losing useful meaning?
- [ ] Do names and outcomes agree across the sidebar, headers, cards and the library?
- [ ] Can the task be completed with keyboard and touch, with clear focus and labels?
- [ ] Do empty, success and error states explain what happens next where needed?
- [ ] Does a bad input preserve what was typed and say how to fix it?
- [ ] Can the visitor tell which library call produced each result?

Fix applicable failures before calling the work done. If a browser check is
unavailable, report that gap explicitly. Verify affected behaviour through the
`changing-demo-ui` test workflow; do not add tests that only assert word counts
or styling.

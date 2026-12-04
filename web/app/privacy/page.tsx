import type { Metadata } from "next";
import LegalLayout from "../../components/LegalLayout";
import { OG_IMAGE } from "../../lib/site";

export const metadata: Metadata = {
  title: "Privacy",
  description:
    "Gungun keeps tasks, notes, focus sessions and calendar tokens on your own PC. No account, no telemetry, no analytics — and this site sets no cookies.",
  alternates: { canonical: "/privacy" },
  /* A page-level openGraph replaces the layout's object rather than merging into it, so the card
     has to be named here too — otherwise this preview goes out without an image. */
  openGraph: {
    title: "Privacy — Gungun",
    type: "article",
    url: "/privacy",
    siteName: "Gungun",
    images: [OG_IMAGE]
  },
  twitter: {
    card: "summary_large_image",
    title: "Privacy — Gungun",
    description:
      "Gungun keeps tasks, notes, focus sessions and calendar tokens on your own PC. No account, no telemetry, no analytics — and this site sets no cookies.",
    images: [OG_IMAGE.url]
  }
};

const TOC = [
  { id: "short", label: "The short version" },
  { id: "stored", label: "What is stored" },
  { id: "calendar", label: "Calendar connections" },
  { id: "network", label: "What goes online" },
  { id: "site", label: "This website" },
  { id: "control", label: "Your control" },
  { id: "contact", label: "Questions" }
] as const;

export default function PrivacyPage() {
  return (
    <LegalLayout
      title="Privacy"
      lede="Gungun has no account, no server and no analytics. What you type into it stays in one folder on your own PC — this page lists exactly what that folder holds, and what leaves the machine when you link a calendar."
      updated="Last updated 4 December 2026 · Covers Gungun 1.0.0 and this website"
      toc={TOC}
    >
      <section id="short">
        <h2>The short version</h2>
        <p>
          There is no Gungun account and no Gungun backend. The app does not send usage data, crash
          reports or diagnostics anywhere, because there is nowhere for them to go: the network
          requests it makes are the calendar calls you set up yourself, and - when you open Settings
          or when Automatic mode's six-hour timer is due - a check for a newer release on GitHub.
          That check sends nothing but the request itself.
        </p>
        <p>
          <strong>No data is sold, shared or mined.</strong> There is no server holding your tasks,
          and no third-party analytics library in the app.
        </p>
      </section>

      <section id="stored">
        <h2>What is stored, and where</h2>
        <p>
          Everything lives in <code>%LOCALAPPDATA%\Gungun</code>. The folder is yours: copy it, back
          it up, or delete it.
        </p>
        <table>
          <thead>
            <tr>
              <th>File</th>
              <th>Contents</th>
            </tr>
          </thead>
          <tbody>
            <tr>
              <td>gungun.db</td>
              <td>
                An SQLite database: your tasks and their completion dates, the scratchpad note, and
                one row per focus session.
              </td>
            </tr>
            <tr>
              <td>settings.json</td>
              <td>
                Plain text preferences — the shortcut, the hover band and pill switches, card order
                and visibility, focus length, sound settings, and the calendar client ID and tenant
                you entered.
              </td>
            </tr>
            <tr>
              <td>Token file</td>
              <td>
                The calendar access and refresh tokens, encrypted with DPAPI for your Windows user.
                Another account on the same machine cannot read them.
              </td>
            </tr>
            <tr>
              <td>gungun.log</td>
              <td>
                A diagnostic log the app appends to while it runs. Reminder events are written by
                their local identifier only — never an event title, a task title or note text — so
                the log can be shared for support without describing your day.
              </td>
            </tr>
          </tbody>
        </table>
        <p>
          There is no cloud sync and no hidden copy elsewhere. Pinning Gungun to another machine
          means copying the folder yourself.
        </p>
      </section>

      <section id="calendar">
        <h2>Calendar connections</h2>
        <p>
          Linking a calendar is optional and uses OAuth with PKCE against <em>your own</em> client
          ID: you create the app registration with Google or Microsoft, and paste its ID into Gungun.
          There is no shared Gungun client credential, and no intermediary server sitting between the
          app and the provider.
        </p>
        <p>The scopes requested are the narrowest that still show a day:</p>
        <ul>
          <li>
            <strong>Google</strong> — <code>calendar.readonly</code>, read access only.
          </li>
          <li>
            <strong>Microsoft</strong> — <code>offline_access</code> and <code>Calendars.Read</code>,
            so the app can refresh a token and read events.
          </li>
        </ul>
        <p>
          Tokens are sealed with DPAPI (user scope) and never leave the machine. Gungun cannot write
          to, move or delete anything in your calendar. Google or Microsoft still see the requests
          the app makes to them, under their own privacy policies — that part is between you and
          whichever provider you link.
        </p>
      </section>

      <section id="network">
        <h2>What actually goes online</h2>
        <p>The app talks to these hosts and no others:</p>
        <ul>
          <li>
            <code>accounts.google.com</code>, <code>oauth2.googleapis.com</code> and{" "}
            <code>www.googleapis.com</code> for Google sign-in and events.
          </li>
          <li>
            <code>login.microsoftonline.com</code> and <code>graph.microsoft.com</code> for
            Microsoft sign-in and events.
          </li>
          <li>
            <code>api.github.com</code>, <code>github.com</code> and GitHub's asset hosts for the
            update check and the installer download, and only when you open Settings or when
            Automatic mode is on and six hours have passed. Installers are verified against their
            published SHA-256 before they can run.
          </li>
        </ul>
        <p>
          There is no licence check, no heartbeat and no telemetry endpoint. Unlink the calendar and
          leave the updater on Manual, and the app makes no network requests at all.
        </p>
      </section>

      <section id="site">
        <h2>This website</h2>
        <p>
          The site sets no cookies, runs no analytics and loads no third-party scripts. There is no
          consent banner because there is nothing to consent to.
        </p>
        <p>Two things are outside the page&rsquo;s control:</p>
        <ul>
          <li>
            <strong>Fonts</strong> are served by Google Fonts, which receives the request — your IP
            address, browser and the page you came from — under Google&rsquo;s privacy policy.
          </li>
          <li>
            <strong>Hosting</strong> is Cloudflare Pages, which serves this site as static files
            from Cloudflare&rsquo;s edge network. As any web host does, Cloudflare keeps standard
            request logs (IP address, user agent, requested path).
          </li>
        </ul>
        <p>
          No form on this site collects anything, and the site has no database of its own. There is
          no application server behind it either: the download links are redirect rules evaluated at
          Cloudflare&rsquo;s edge, which hand you straight to GitHub Releases rather than proxying
          the file through a process that could record the request. Each installer ships with a
          published SHA-256 so the bytes can be checked before they are run.
        </p>
      </section>

      <section id="control">
        <h2>Your control</h2>
        <ul>
          <li>
            <strong>Unlink a calendar</strong> in Settings → Calendars &amp; Meetings; the stored tokens are
            discarded.
          </li>
          <li>
            <strong>Revoke access</strong> at{" "}
            <a href="https://myaccount.google.com/permissions" rel="noreferrer" target="_blank">
              Google
            </a>{" "}
            or{" "}
            <a href="https://account.live.com/consent/Manage" rel="noreferrer" target="_blank">
              Microsoft
            </a>
            , which cuts Gungun off even if a token were left behind.
          </li>
          <li>
            <strong>Delete everything</strong> by removing <code>%LOCALAPPDATA%\Gungun</code> while
            the app is closed. There is no remote copy to clean up.
          </li>
          <li>
            <strong>Uninstall</strong> from Windows Settings → Apps; the folder above is left in
            place, so remove it by hand if you want the data gone too.
          </li>
        </ul>
      </section>

      <section id="contact">
        <h2>Questions</h2>
        <p>
          Read the source: the calendar client and the token store are small enough to check the
          claims on this page yourself. Licence terms are on the{" "}
          <a href="/licence">licence page</a>.
        </p>
      </section>
    </LegalLayout>
  );
}

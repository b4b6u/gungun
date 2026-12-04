import type { Metadata } from "next";
import LegalLayout from "../../components/LegalLayout";
import { OG_IMAGE } from "../../lib/site";

export const metadata: Metadata = {
  title: "Licence",
  description:
    "Gungun is free and open source under the MIT licence. Read the MIT text and the licences of the Microsoft, SQLite and type components it ships with.",
  alternates: { canonical: "/licence" },
  /* A page-level openGraph replaces the layout's object rather than merging into it, so the card
     has to be named here too — otherwise this preview goes out without an image. */
  openGraph: {
    title: "Licence — Gungun",
    type: "article",
    url: "/licence",
    siteName: "Gungun",
    images: [OG_IMAGE]
  },
  twitter: {
    card: "summary_large_image",
    title: "Licence — Gungun",
    description:
      "Gungun is free and open source under the MIT licence. Read the MIT text and the licences of the Microsoft, SQLite and type components it ships with.",
    images: [OG_IMAGE.url]
  }
};

const TOC = [
  { id: "mit", label: "The MIT licence" },
  { id: "free", label: "Everything is included" },
  { id: "means", label: "What it lets you do" },
  { id: "third-party", label: "Third-party components" },
  { id: "brand", label: "The name and the bird" },
  { id: "contributions", label: "Contributions" }
] as const;

const MIT_TEXT = `MIT License

Copyright (c) 2026 Gungun contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.`;

export default function LicencePage() {
  return (
    <LegalLayout
      title="Licence"
      lede="Gungun is free and open source under the MIT licence: use it, read it, change it, ship it inside something else. Below is the MIT text in full, what it lets you do, and the licences of the components it ships with."
      updated="Last updated 29 November 2026 · Applies to Gungun 1.0.4"
      toc={TOC}
    >
      <section id="mit">
        <h2>The MIT licence</h2>
        <p>
          The application, this website and the entire source are released under MIT.
        </p>
        <pre>{MIT_TEXT}</pre>
      </section>

      <section id="free">
        <h2>Everything is included</h2>
        <p>
          <strong>One build, nothing gated.</strong> The setup exe carries the whole application —
          the four cards, calendar reminders, seven-day Insights, the focus-expiry tray, the Paper
          theme and both card finishes. There is no licence key to activate, no upgrade path and no feature that
          waits for a purchase, because there is no purchase.
        </p>
        <ul>
          <li>
            <strong>No account, no expiry.</strong> Nothing asks you to sign in, nothing stops
            working after a trial, and nothing on your machine calls home to check a licence.
          </li>
          <li>
            <strong>The source is the product.</strong> What ships in the installer is what is in
            the repository: build it yourself, or download the setup file.
          </li>
          <li>
            <strong>Downloads come from this project.</strong> The installer is published on this
            project&rsquo;s own release page, beside its SHA-256.
          </li>
        </ul>
        <p>
          If you want to support the work,{" "}
          <a href="https://ko-fi.com/b4b6u" rel="noreferrer" target="_blank">
            Ko-fi
          </a>{" "}
          takes tips — a donation is a thank-you, never a purchase and never a condition of using
          Gungun.
        </p>
      </section>

      <section id="means">
        <h2>What it lets you do</h2>
        <ul>
          <li>
            <strong>Run it anywhere.</strong> Personal, academic or commercial use, on as many
            machines as you like, at no cost.
          </li>
          <li>
            <strong>Change it.</strong> Fork the source, strip the calendar card out, rewrite the
            timer — no permission needed.
          </li>
          <li>
            <strong>Pass it on.</strong> Bundle Gungun into another product, or sell a build, as long
            as the copyright notice and the permission notice travel with it.
          </li>
        </ul>
        <p>
          What it does not give you is a warranty: if the timer misses a meeting, the licence says
          the authors are not liable. Keep the notices, and you are done — MIT has no copyleft
          clause, so your own changes can stay closed if you want them to.
        </p>
        <p>
          <strong>Redistributing a build?</strong> Ship the licence text beside the binary. A
          self-signed or missing code signature will still make Windows warn about the publisher —
          that is separate from the licence.
        </p>
      </section>

      <section id="third-party">
        <h2>Third-party components</h2>
        <p>
          Gungun is native C# rather than a bundled browser, so the list is short. These are the
          pieces that end up in a published build, with their own terms:
        </p>
        <table>
          <thead>
            <tr>
              <th>Component</th>
              <th>Licence</th>
              <th>Notes</th>
            </tr>
          </thead>
          <tbody>
            <tr>
              <td>Windows App SDK · WinUI 3</td>
              <td>Microsoft Software License Terms</td>
              <td>
                Microsoft. Shipped inside the installer; the terms allow distributing the runtime
                alongside an application.
              </td>
            </tr>
            <tr>
              <td>.NET 8 runtime</td>
              <td>MIT</td>
              <td>Microsoft. Bundled into the package, so nothing needs installing first.</td>
            </tr>
            <tr>
              <td>Entity Framework Core · Microsoft.Data.Sqlite · Microsoft.Extensions.*</td>
              <td>MIT</td>
              <td>
                Microsoft. Reads and writes <code>gungun.db</code>.
              </td>
            </tr>
            <tr>
              <td>Microsoft.Win32.SystemEvents · System.Memory · System.Numerics.Tensors</td>
              <td>MIT</td>
              <td>Microsoft. Notices when the PC suspends or the display changes.</td>
            </tr>
            <tr>
              <td>WebView2</td>
              <td>BSD-3-Clause</td>
              <td>Microsoft. The web view the Windows App SDK links against.</td>
            </tr>
            <tr>
              <td>SQLitePCLRaw</td>
              <td>Apache-2.0</td>
              <td>Eric Sink and contributors. The .NET binding over the native library.</td>
            </tr>
            <tr>
              <td>SQLCipher</td>
              <td>BSD-style</td>
              <td>Zetetic LLC. Encrypts <code>gungun.db</code> with the key Windows seals for you.</td>
            </tr>
            <tr>
              <td>SQLite</td>
              <td>Public domain</td>
              <td>The SQLite authors dedicated it to the public domain.</td>
            </tr>
            <tr>
              <td>Bricolage Grotesque · Instrument Sans · IBM Plex Mono · Londrina Solid · DM Sans</td>
              <td>SIL Open Font License 1.1</td>
              <td>Headings, body and code on this site, served through Google Fonts.</td>
            </tr>
          </tbody>
        </table>
        <p>
          The Windows SDK build tools are used to compile and sign but are not redistributed, and
          there are no other third-party libraries in the app — no charting package, no UI kit and no
          bundled font. The full notices, including the copyright lines and the licence texts, ship
          next to the executable as{" "}
          <code>THIRD_PARTY_NOTICES.md</code> and are shown in Settings › About › Licences. They are
          also in the repository:{" "}
          <a href="https://github.com/b4b6u/Gungun/blob/main/THIRD_PARTY_NOTICES.md">
            THIRD_PARTY_NOTICES.md
          </a>
          .
        </p>
      </section>

      <section id="brand">
        <h2>The name and the bird</h2>
        <p>
          The MIT licence covers the code. It does not hand over the Gungun name or the hummingbird
          mark, which identify this project: a fork is welcome, but it should ship under its own name
          and icon so people can tell the two apart. The logo itself is included in the repository
          for building and distributing Gungun, not for unrelated branding.
        </p>
      </section>

      <section id="contributions">
        <h2>Contributions</h2>
        <p>
          Bug reports, fixes and features are welcome in the repository. Anything merged is accepted
          under the same MIT terms, so the project stays equally free for everyone who picks it up
          next.
        </p>
        <p>
          How the app handles your data is on the <a href="/privacy">privacy page</a>.
        </p>
      </section>
    </LegalLayout>
  );
}

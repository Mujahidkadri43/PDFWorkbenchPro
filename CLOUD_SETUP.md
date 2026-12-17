# Cloud Setup Guide — OneDrive, Google Drive & Dropbox

PDF Workbench Pro can open documents directly from **Microsoft OneDrive**,
**Google Drive** and **Dropbox**, and save changes back to the same cloud file.

Each service requires a free **app registration in your own account**. This is
how Microsoft/Google/Dropbox identify the app asking for access — the values
below belong to you, are entered once in **Settings** inside PDF Workbench Pro,
and are never shared with anyone else. Sign-in itself happens in your browser;
the app never sees your password. Tokens are stored encrypted (Windows DPAPI)
on your PC only.

> You only need to set up the services you actually use.

---

## 1. Microsoft OneDrive (about 5 minutes)

1. Go to the [Microsoft Entra admin center](https://entra.microsoft.com) and sign in
   with the Microsoft account you use for OneDrive (personal or work).
2. Open **Identity → Applications → App registrations → New registration**.
3. Name: `PDF Workbench Pro`
4. Supported account types: **Accounts in any organizational directory and personal Microsoft accounts**.
5. Redirect URI: platform **Public client/native (mobile & desktop)**, value `http://localhost`
6. Click **Register**. On the Overview page copy the **Application (client) ID**.
7. Open **API permissions → Add a permission → Microsoft Graph → Delegated permissions** and add:
   - `User.Read`
   - `Files.ReadWrite`
8. Open **Authentication** and set **Allow public client flows** to **Yes**, then Save.
9. In PDF Workbench Pro: **Settings** → paste the Client ID under *Microsoft OneDrive*
   (leave Tenant as `common`) → **Save** → **Connect** on the OneDrive card.

## 2. Google Drive (about 5–10 minutes)

1. Go to the [Google Cloud Console](https://console.cloud.google.com) and sign in.
2. Create a new project, e.g. `PDF Workbench Pro`.
3. Open **APIs & Services → Library**, search **Google Drive API**, click **Enable**.
4. Open **APIs & Services → OAuth consent screen**:
   - User type: **External**, then fill in the app name (`PDF Workbench Pro`) and your email.
   - On the **Test users** step, add your own Google account email.
   - Leave the app in **Testing** status — that is fine for personal use.
     (Google may show an "unverified app" warning when you sign in; choose
     **Advanced → Go to PDF Workbench Pro** to continue. It is your own app.)
5. Open **APIs & Services → Credentials → Create credentials → OAuth client ID**:
   - Application type: **Desktop app**, name `PDF Workbench Pro`.
   - Copy the **Client ID** and **Client Secret**.
6. In PDF Workbench Pro: **Settings** → paste both values under *Google Drive*
   (the secret is stored encrypted on your PC) → **Save** → **Connect** on the Google Drive card.

The app requests the `https://www.googleapis.com/auth/drive` scope so it can
browse your existing PDFs and save changes back to the same file. Because the
registration is yours, only you can sign in to it (plus any test users you add).

## 3. Dropbox (about 5 minutes)

1. Go to the [Dropbox App Console](https://www.dropbox.com/developers/apps) and sign in.
2. Click **Create app**:
   - API: **Scoped access**
   - Access type: **Full Dropbox** (so it can open PDFs anywhere in your Dropbox)
   - Name: `PDF Workbench Pro` (if the name is taken, add your initials, e.g. `PDF Workbench Pro MK`)
3. On the app's **Settings** tab:
   - Copy the **App key**.
   - Under **OAuth 2 → Redirect URIs**, add exactly: `http://localhost:53682/`
4. Open the **Permissions** tab and enable:
   - `account_info.read`
   - `files.metadata.read`
   - `files.content.read`
   - `files.content.write`
   Then click **Submit**.
5. In PDF Workbench Pro: **Settings** → paste the App Key under *Dropbox* →
   **Save** → **Connect** on the Dropbox card.

---

## Using cloud documents

- **Open:** Home screen cloud cards, the toolbar cloud buttons, or
  **File → Open from Cloud**. Browse folders, double-click a PDF — it downloads
  to a local cache (`%LocalAppData%\PDFWorkbenchPro\CloudCache`) and opens.
- **Save back:** edit as usual, then **Ctrl+S** (or **File → Save to Cloud**).
  If the file was changed in the cloud since you opened it, you will get a
  conflict message instead of silently overwriting it.
- **Upload a local document:** **File → Upload to Cloud** (or the Tools pane),
  choose the folder, and future saves update that cloud copy.
- **Disconnect:** Home card **Disconnect** button — this deletes the stored
  sign-in tokens from your PC.

## Troubleshooting

| Message | Fix |
| --- | --- |
| "…is not set up yet" | Paste the values in **Settings** (see the section above for that service). |
| Google "unverified app" | Expected for your own Testing app: **Advanced → Go to PDF Workbench Pro**. Make sure your email is added as a Test user. |
| Dropbox redirect error | The redirect URI in the Dropbox console must be exactly `http://localhost:53682/` (with trailing slash). |
| OneDrive sign-in loop | Check **Allow public client flows = Yes** and that the redirect URI platform is **Public client/native** with value `http://localhost`. |
| Sign-in window never returns | Finish sign-in in the browser within 5 minutes; check no firewall/antivirus blocks the app listening on localhost. |

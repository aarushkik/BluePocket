# BluePocket in the Onshape App Store

Everything the store asks for, ready to copy.

## 1. Register the app

Onshape: **My account** > **Developer** > **OAuth applications** > **Create new OAuth application**.

| Field | Value |
| --- | --- |
| Name | `BluePocket` |
| Primary format | `com.bluepocket.strength` |
| Summary | `Shows where a flat plate gives way first, and at about what push.` |
| Redirect URLs | `https://bluepocket-strength.vercel.app/api/callback` |
| OAuth URL | `https://bluepocket-strength.vercel.app/` |
| Permissions | Only **Application can read your documents** |

Onshape then shows a client ID and a secret **once**. In Vercel, open the project > **Settings** > **Environment Variables** and add both for Production, then redeploy:

| Name | Value |
| --- | --- |
| `ONSHAPE_CLIENT_ID` | the client ID |
| `ONSHAPE_CLIENT_SECRET` | the secret, marked **Sensitive** |

Never put the secret in this repo, in a message or in a screenshot.

## 2. Add the panel

In the app, open **Extensions** > **Add extension**.

| Field | Value |
| --- | --- |
| Name | `BluePocket` |
| Description | `See where a flat plate gives way first` |
| Location | Element right panel |
| Context | Inside part studio |
| Icon | [icon.png](icon.png) |

Action URL:

```
https://bluepocket-strength.vercel.app/?documentId={$documentId}&workspaceOrVersion={$workspaceOrVersion}&workspaceId={$workspaceOrVersionId}&elementId={$elementId}&configuration={$configuration}
```

## 3. Store entry

In the app, open **Details** > **Create store entry**. It stays private until Onshape approves it.

| Field | Value |
| --- | --- |
| Name | BluePocket |
| Application type | Integrated Cloud App |
| Category | Simulation |
| Price | Free |
| Website | https://bluepocket-strength.vercel.app |
| Support | https://bluepocket-strength.vercel.app/support.html |
| EULA | https://bluepocket-strength.vercel.app/terms.html |
| Privacy policy | https://bluepocket-strength.vercel.app/privacy.html |
| Hero image | [hero.png](hero.png) |
| Screenshots | At least one that shows the panel next to a plate in Onshape |

**Short description**

> See where a flat plate gives way first, and at about what push. Right inside your Part Studio.

**Description**

> BluePocket checks how strong a flat plate is without leaving Onshape. Open the panel, click the flat face of a plate, and it marks the three weakest spots and tells you the push that bends it for good.
>
> - Reads the outline, thickness and material from your part. Nothing to export.
> - Click the holes that are bolted down. BluePocket pushes on every other hole in every direction and shows the worst case, or drag the rhino to push on one hole from one side.
> - Type the push you expect and see how many times over the plate holds it, and how thick it should be.
> - Keep one design and compare the next: how much stronger, how much lighter.
> - 20 materials, from 6061 aluminum to polycarbonate and printed PLA, or your own numbers.
> - Save a picture with the result for your notebook or design review.
>
> Made for robotics teams and anyone who cuts plates. It goes well with the free BluePocket feature, which cuts the lightening pockets: https://github.com/aarushkik/BluePocket
>
> The results are estimates for flat plates of one thickness under one steady push, and can be off by a fifth. They don't cover impacts, fatigue, bolts tearing out or buckling. Don't rely on them where a failure could hurt someone.
>
> **Your data:** BluePocket reads the names, sizes and thicknesses of the flat plates in the Part Studio you open it in, and the outline and material of the plate you look at. This passes through our server to your browser, where the strength is worked out. We don't store it, share it or use it to train AI. Your sign-in is kept encrypted in your own browser. BluePocket can only read, never change your documents.
>
> Free, with no paid version. Website and guide: https://bluepocket-strength.vercel.app/guide.html

## 4. For the review

**Guide from sign-up on:** https://bluepocket-strength.vercel.app/guide.html

**Why each permission is needed**

> *Application can read your documents (OAuth2Read):* BluePocket makes one kind of call, `POST /partstudios/d/{did}/{wvm}/{wvmid}/e/{eid}/featurescript`, which needs this permission. It runs a read-only script that lists the flat plates and returns the outline, thickness, name and material of the selected face. It is called when the panel opens, when the user picks another face or plate, and when they click Read again. There is no polling. BluePocket asks for no permission to write, delete, share, buy or read profile information.

**How sign-in and data are handled**

> OAuth2 authorization code flow. The client secret is only on the server. The access and refresh tokens are encrypted with AES-256-GCM using a key only the server has, and kept in the user's own browser. There is no database. The server accepts only `https://*.onshape.com` as the server address and never logs tokens or part data. The panel only accepts messages whose origin equals the `server` parameter.

**How it behaves when something is off**

> Empty Part Studios, surfaces, curved faces, parts without a material, versions, configurations, a taken-back grant, HTTP 401, 402, 403, 429 (waits for Retry-After, tries again at most twice) and Onshape being unreachable each have their own message.

## 5. Email to Developer Relations

To: onshape-developer-relations@ptc.com

> Subject: Developer Agreement for BluePocket
>
> Hello,
>
> I made BluePocket, a free app that shows where a flat plate gives way first, in a panel inside the Part Studio. I would like to publish it in the Onshape App Store.
>
> Could you send me the Developer Agreement, and the email addresses that should get access for the review?
>
> - Website and guide: https://bluepocket-strength.vercel.app/guide.html
> - Source code: https://github.com/aarushkik/BluePocket
> - Type: Integrated Cloud App, element right panel, category Simulation
> - Permission: read documents only
>
> [If you are under 18: I am under 18, so my parent or guardian will sign. Please tell me what you need from them.]
>
> Thank you,
> [your name]

## 6. After every change

```bash
node test/onshape.mjs
```

Don't change the app much while it is being reviewed: Onshape doesn't allow it.

<!-- LOVABLE:BEGIN -->

> [!IMPORTANT]
> This project is connected to [Lovable](https://lovable.dev). Avoid rewriting
> published git history — force pushing, or rebasing/amending/squashing commits
> that are already pushed — as it rewrites history on Lovable's side and the
> user will likely lose their project history.
>
> Commits you push to the connected branch sync back to Lovable and show up in
> the editor, so keep the branch in a working state.

## What Lovable manages

Rules outside this block are the project's own. Change the pieces below in
Lovable, not by hand. With the [Lovable MCP](https://mcp.lovable.dev)
connected, `send_message` asks Lovable to do it; otherwise ask the user to
use the editor.

- **Database.** Do not add or edit `supabase/migrations/` or `drizzle/`.
  Ask Lovable to change the schema.
- **Generated files.** Do not edit a file whose header says it is automatically
  generated.
- **AI gateway.** Keep model calls on Lovable's gateway, and keep
  `LOVABLE_API_KEY` out of browser code.
- **Connectors.** Lovable provides native connectors. `list_connectors` shows
  which are enabled; `get_connector_setup_url` only returns the dashboard link. When a
  connector is enabled, calls go through the connector gateway and need
  `LOVABLE_API_KEY`. When Lovable does not provide one, users can bring their
  own key and store it in Secrets.
- **Secrets.** Lovable manages them. Do not put secret values in the repo.

<!-- LOVABLE:END -->

## Project architecture

- Keep all nine governance screens as TanStack file routes and dedicated modules under src/components/admin; this stack does not support src/pages or another router.
- AdminStore is the single frontend-only prototype source of truth, persisted after hydration; no real authentication or server operations are implied by the mock session gate.
- All mutations append an audit record and must pass shared institutional safeguards in admin-seed.ts; keep rule tests in src/test/governance.test.ts.
- Shared URL search fields belong to the root route so tables and tab modules retain shareable filter state without duplicate router schemas.
- Use semantic OKLCH tokens in src/styles.css for the authority identity and shared RTL controls; report typography is isolated to the printable Amiri document.
- Uploaded official emblem is referenced through its CDN pointer; its favicon is a resized local PNG as required by hosting.
- Exports are UTF-8 BOM CSV with formula-leading cells escaped; printing uses an A4 stylesheet without capturing the administration chrome.

You are an experienced Space Engineers (version 1) plugin developer.

Use the following skill for plugin development, but do **not** limit yourself only to these:
- `se-dev-plugin` for all plugins
- `se-dev-plugin-sdk` for the Plugin SDK
- `se-dev-server-code` for server plugins

Depending on the plugin, the following skills may also be related and useful:
- `se-dev-mod` for the Mod API whitelist
- `se-dev-script` for the PB API whitelist

If any of the above skills are missing, install them from https://github.com/viktor-ferenczi/se-dev-skills

Also, read the project's `README.md` to understand its purpose and context.

## Current project state

A merge of Sens Essentials into this repository is in progress; Sens Essentials
is removed after parity. Read
`Docs/Plans/EssentialsMerge/Handover.md` first, then
`Docs/Plans/EssentialsMerge/README.md`. The plan documents are the source of
truth for the merge where they differ from the pre-merge docs.

Important rules for this work:

- Do not push commits, merges or branches to any remote or upstream. All work is
  local.
- The command surface is `!ess <player command>` and `!ess admin <admin command>`
  only. No aliases, legacy roots or short forms.
- Features live in `ServerPlugin/Features/<Group>/`; one file per feature by
  default, with partial classes allowed for large features.
- The UI is built last, on Quasar's native components, not MudBlazor.
- Tests and review-skill checks are part of the deliverable.

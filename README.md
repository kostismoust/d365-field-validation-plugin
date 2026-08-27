# D365 Field Validation Plugin — with Fallback Category Resolution

A **server-side plugin** (C# / .NET) for Microsoft Dynamics 365 / Dataverse that enforces business-rule validation directly at the **data layer**, guaranteeing consistency across every possible entry point: the main form, editable grids, Excel import, Web API calls, and Power Automate flows.

Client-side (JavaScript) validation can always be bypassed — grid edits, bulk data import, and direct API calls skip form-level `OnChange`/`OnSave` handlers entirely. This plugin closes that gap by validating on the **server**, synchronously, before the record is committed.

## ✨ What it does

This is a generalized template based on a real production pattern used to validate time/expense-style entries in a Dynamics 365 Project-based entity, but written against a **generic, self-contained schema** so it can be adapted to any entity/relationship.

1. **Validation 1 — Required Related Record**
   Blocks Create/Update of the primary entity if a required parent/related record (e.g. a task or category reference) is missing. Throws a business-friendly `InvalidPluginExecutionException` so the user sees a clear message instead of a silent failure.

2. **Validation 2 — Required Rate/Value Check with Fallback Resolution**
   Checks whether the resolved category/role for the record has a valid configured rate. If not, instead of immediately blocking, the plugin performs a **fallback lookup** against a related assignment table to resolve the *actual* category for the referenced resource (prioritizing any record flagged as default). If a valid rate is found via the fallback, the plugin:
   - allows the record to save, **and**
   - **auto-corrects** the originally-resolved (incorrect) category on the target record to the resolved one — fixing the data at the source instead of just blocking the symptom.

   This fallback pattern is useful whenever a "default" lookup value can silently mask a more specific, correct value that lives in a related table.

## 🏗️ Architecture

- **Registration:** `Create` and `Update` messages on the target entity, **PreOperation** stage, **Synchronous** mode — ensures validation runs before the data is committed, and applies uniformly regardless of the calling client.
- **Images:** A `PreImage` on the Update step captures the previous state of key attributes, needed since Update messages only carry the changed fields (the target may not contain the parent/related lookup if it wasn't part of the edit).
- **Filtering attributes:** The Update step is registered with attribute filtering so the plugin only fires when relevant fields actually change — reducing unnecessary executions.
- **Isolation:** Sandbox isolation, Database storage — standard, safe defaults for a managed solution.

## 📦 Project Structure

```
src/
├── FieldValidationPlugin.cs        # Main plugin: IPlugin implementation, validations 1 & 2
└── CategoryFallbackResolver.cs     # Helper: resolves the "real" category for a resource via a related assignment table
FieldValidationPlugin.csproj
```

## 🔧 Configuration Points (adapt to your environment)

| Constant / Concept                     | Purpose                                                              |
|-----------------------------------------|------------------------------------------------------------------------|
| `TargetEntityLogicalName`              | The entity this plugin validates (e.g. your time-entry-like entity).  |
| `RequiredParentLookupField`            | The lookup that must be populated (Validation 1).                     |
| `CategoryLookupField` / `RateLookupField` | Fields used to resolve and validate a rate/value (Validation 2).   |
| `AssignmentRelationshipEntity`         | The related table used for fallback category resolution.              |

## 🚀 Deployment

1. **Build** the plugin assembly (strong-named, .NET Framework 4.7.2 target for classic Dataverse plugin compatibility).
2. Register via the **Plugin Registration Tool (PRT)**:
   - Register the assembly (Sandbox isolation, Database storage).
   - Register a step on `Create`, stage `PreOperation`, mode `Synchronous`.
   - Register a step on `Update`, stage `PreOperation`, mode `Synchronous`, with attribute filtering and a `PreImage`.
3. **Always test in a Sandbox/Dev environment first.** Recommended flow: Discovery → Dry-run (test records only) → Apply → Verify → clean up test data.
4. Promote to Production as part of a **Managed solution**.

## ↩️ Rollback

- **Fast rollback:** In PRT, right-click each registered step → **Disable** (takes effect immediately, no uninstall required, < 1 minute).
- **Full rollback:** Update the plugin assembly back to a previous backup DLL via PRT ("Update" the assembly, not re-register), or remove the managed solution entirely.

## 🧪 Testing Notes

Before enabling any validation broadly, test with disposable records:
- Confirm the Create step correctly **blocks** when the required field is missing.
- Confirm the Update step correctly reads the previous state via the `PreImage` when the changed field isn't present in the request `Target`.
- For the fallback logic, confirm via plugin trace logs that the resolver is only invoked when the primary lookup fails, and that it correctly identifies a default-flagged related record when multiple exist.

## 📄 License

MIT — see [LICENSE](./LICENSE).

---
*This is a generalized, sanitized template extracted from a real production plugin pattern. All entity names, field names, and business context have been abstracted/renamed to remove any client- or company-specific information.*

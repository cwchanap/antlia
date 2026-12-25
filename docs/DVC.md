# Antlia asset storage

DVC uses the [Antlia Drive folder](https://drive.google.com/drive/folders/1jRGW6PeFQ-TXdLA2DTyPAVGncvcTelMV). A checkout without tracked `.dvc` pointers still carries its binaries in Git. The following restore instructions apply to revisions with pointers.

## Setup and restore

Use Python 3.12 and uv. Keep the virtual environment outside the Godot project.

```sh
uv venv --python 3.12 ../antlia-dvc
. ../antlia-dvc/bin/activate
uv pip install --require-hashes --build-constraints requirements-dvc.txt -r requirements-dvc.txt
dvc status
```

On a fresh clone, use `dvc pull -j 4` before opening Godot. Verify `dvc status --json` returns `{}`. If you already have the objects locally, `dvc checkout` works offline. In a working copy, inspect both Git and DVC status before switching branches or restoring. Preserve changed or newly generated assets outside the checkout or publish them first. Git stash alone skips ignored binaries. Never automate forced checkout or pull.

Developers need write access and a Desktop OAuth client with the Drive API enabled. Use a private shell with tracing off. Set the client ID and secret in local configuration, then complete browser consent on the same computer as DVC.

```sh
dvc remote modify --local gdrive_storage gdrive_client_id "$GDRIVE_CLIENT_ID"
dvc remote modify --local gdrive_storage gdrive_client_secret "$GDRIVE_CLIENT_SECRET"
```

Keep keys and tokens outside the repository. Keep `.dvc/config.local` private and ignored. For headless reads share the folder with a Viewer service account, set `gdrive_use_service_account true` via `dvc remote modify --local gdrive_storage`, and supply the raw service account JSON through `GDRIVE_CREDENTIALS_DATA` only for the pull. Store that value as a GitHub Actions secret. Never give CI developer credentials. Fork PRs without secrets need a warm cache.

### Headless restore in a managed workspace

With the Viewer key in the private environment variable `GDRIVE_SA_JSON`, run the following in a clean clone. The local setting persists in this checkout.

```sh
dvc remote modify --local gdrive_storage gdrive_use_service_account true
GDRIVE_NON_INTERACTIVE=1 GDRIVE_CREDENTIALS_DATA="$GDRIVE_SA_JSON" dvc pull -j 4
dvc status --json
```

If your HTTPS proxy supplies a trusted CA bundle in `SSL_CERT_FILE`, set `HTTPLIB2_CA_CERTS` to that path before pulling. To switch this checkout back to a developer account, run `dvc remote modify --local --unset gdrive_storage gdrive_use_service_account` before configuring OAuth.

For the initial migration the connected Drive account uploaded DVC cache objects under `files/md5`. The Viewer account independently read them through DVC. This worked without a browser login or a developer token in the workspace. A Desktop OAuth client JSON alone does not authorize future writes. Use an authorized developer checkout for normal updates.

## Updating an asset

Run `dvc add` on the specific new or edited file. Review staged changes because autostaging is enabled. For example, after editing the bus stop source, run

```sh
dvc add Art/bus-stop-details.blend
git diff --cached --stat
dvc status
dvc push -j 4
```

Push assets successfully before publishing the corresponding Git pointers. Keep Godot sidecars in Git. Review obsolete pointers when regenerating building chunks. For an intentional deletion remove the matching stage with `dvc remove path/to/file.glb.dvc` and review the ignore rules and sidecar changes. Never run cloud garbage collection automatically. Local `dvc gc -w` prunes objects needed by other revisions, so first ensure they are backed up and the cache is private to this checkout.

## CI and recovery

CI on main and PRs restores a cache keyed by DVC metadata. It tries offline checkout and clean status first, then pulls missing objects as Viewer if necessary. On a prefix hit or miss it prunes the local cache and saves it before building. Record cache size, hit rate, restore time and Drive API use before expanding this pilot.

Keep the Actions secret `GDRIVE_CREDENTIALS_DATA` as raw Viewer JSON. The restore script passes it only to `dvc pull` and suppresses that command's output because log masking can miss fragments of a JSON key. If retries fail, check Viewer access and reproduce the pull in a private checkout. Keep tracing off and do not publish the raw diagnostics.

### Updating CI dependencies

Pin actions to full commit SHAs and record the release tags in comments. When updating uv, also update the SHA-256 checksum for the Linux x86_64 release archive in `.github/actions/setup-game/action.yml`, which the CI and release workflows share. A Godot upgrade changes the editor checksum there and the export template checksum in `.github/workflows/release.yml`.

Edit `requirements-dvc.in` and regenerate the lock with the uv version pinned in CI. The lock also constrains setuptools for the source build of `antlr4-python3-runtime`.

```sh
uv pip compile --python-version 3.12 --universal --generate-hashes -o requirements-dvc.txt requirements-dvc.in
```

For a targeted dependency update, add `--upgrade-package NAME`. Review version and hash changes, then test the install in a fresh environment and verify both offline checkout and a Viewer pull.

### History and recovery

History cleanup is a separate post-merge operation requiring authorization, a write freeze and a second verified backup. After cleanup use a fresh clone. Only revisions with DVC pointers can restore their assets directly. Recover earlier revisions from the pre-migration mirror.

If Drive limits justify moving to R2, fetch all branches and tags in a complete clone, then run `dvc fetch -r gdrive_storage --all-commits -j 4`. Configure a second S3 remote with local credentials, push with `dvc push -r r2_storage --all-commits -j 4` and verify content and fresh restores across several revisions including an intermediate one. Older revisions need a local remote override. Keep Drive until verification succeeds.

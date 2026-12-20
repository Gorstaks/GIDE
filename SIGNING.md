# Code signing policy

**Preparation only.** GIDE has not been approved by SignPath Foundation. Existing releases are unchanged. Only claim Foundation signing after verifying a specific release.

The proposed publisher credit after acceptance is “Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org/)”.

## Scope and responsibility

The proposed author, reviewer of outside contributions and release approver is the repository owner [Gorstaks](https://github.com/Gorstaks). Confirm these roles and enforce MFA for all project members on GitHub and SignPath before applying. Review all outside contributions, build scripts and workflow changes. A trusted approver must inspect the exact commit, build provenance and signing request for each release.

The only proposed target is **GIDE-Setup-1.0.0.exe** (product GIDE, version 1.0.0.0) built by [the Windows workflow](.github/workflows/signpath.yml). This policy covers the outer installer only. Its contents do not receive individual signatures. Confirm payload licensing and installer eligibility with the Foundation. Do not submit third-party binaries, existing releases or local builds. Confirm source ownership, dependency licenses and the [Foundation conditions](https://signpath.org/terms) before requesting access.

## Privacy and system changes

Inference uses a local model. Model and runtime downloads contact [Hugging Face](https://huggingface.co/privacy), [GitHub](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement) and [Microsoft](https://privacy.microsoft.com/privacystatement). These services receive network request metadata. Generated commands may modify files and contact other services. Review their effects before execution. See [data and privacy](README.md#data--privacy).

## Removal

Use Windows Installed apps to uninstall GIDE. Remove downloaded models and local project histories separately if desired. The installer adds Explorer commands and can update PATH.

## Maintainer checklist

1. Review the [license](LICENSE), release disclosures, dependencies, permissions and privacy notices. Resolve any missing consent or uninstallation steps. Apply at [SignPath Foundation](https://signpath.org/apply) with this repository, its downloads and this policy.
2. After approval, connect only this repository to the SignPath GitHub App. Require verified GitHub Actions origin for this repository, main branch and workflow. Import [artifact.xml](.github/signpath/artifact.xml) as a ZIP configuration. Review the exact product, file and version with each version bump and update both the workflow and server-side configuration. Require manual approval in SignPath.
3. Create a GitHub environment named **signpath-production** restricted to main with required reviewers. Store a submitter-only token in its secret **SIGNPATH_API_TOKEN**. Set **SIGNPATH_ORGANIZATION_ID**, **SIGNPATH_PROJECT_SLUG**, **SIGNPATH_SIGNING_POLICY_SLUG** and **SIGNPATH_ARTIFACT_CONFIGURATION_SLUG** as environment variables in GitHub Actions settings. Set the repository variable **SIGNPATH_APPROVED** to **true** only after approval and configuration.
4. Run [SignPath preparation](https://github.com/Gorstaks/GIDE/actions/workflows/signpath.yml) on main without submission first. Confirm the unsigned artifact and commit. Then dispatch with submission checked and approve the request after review. The signing job has no checkout and cannot publish releases.
5. Verify the signed artifact, timestamp and product version independently. Include a [Code signing policy](https://github.com/Gorstaks/GIDE/blob/main/SIGNING.md) link on download pages and in release notes. Coordinate the release before tagging to avoid publishing unsigned output through an existing release workflow. Never silently replace a previously published file.

Report suspected signing misuse privately through [SignPath Foundation](https://signpath.org/terms) and the project maintainer. Suspend signing while any report is investigated.

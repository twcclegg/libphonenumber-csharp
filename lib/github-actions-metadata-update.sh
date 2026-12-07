#! /bin/bash
# Syncs resources/ from the latest google/libphonenumber release, regenerates the locale
# data, and opens a PR with the result. Building and testing is left to that PR's own
# required status checks rather than duplicated here - see finalize-metadata-release.sh for
# the half that tags the merge commit, creates the GitHub release, and publishes to NuGet
# once the PR merges.
#
# This used to commit and push straight to main. It switched to opening a PR because main
# now requires status checks before any push lands, including from this automation's
# GITHUB_TOKEN - a direct push can never satisfy that (the checks have nothing to run
# against yet), so GitHub rejects it outright.
#
# No open PR: sync, open one with auto-merge off, stop. One already open: regenerate onto the same
# branch, force-push, turn auto-merge on. See
# .claude/skills/syncing-upstream-metadata/reference/changelog-and-release-internals.md for why.
#
# Exit on any error, treat unset variables as errors, and fail a pipeline if any
# stage fails. The pipefail matters here: every network read below is `curl | jq`,
# and without it a failed curl would feed empty input to the parser and the script
# would happily proceed with an empty version string — potentially cutting a bogus
# release. Fail closed instead.
set -euo pipefail

# Exit codes
readonly EXIT_USAGE=2
readonly EXIT_MISSING_PREREQUISITE=3
readonly EXIT_NEEDS_ATTENTION=4

usage() {
    cat <<'EOF'
Usage: github-actions-metadata-update.sh [options] [github-token]

The GitHub token may be supplied as the positional argument or via the
GITHUB_TOKEN environment variable. It is required unless --dry-run is used.

Options:
  --skip-java-check    Continue even when the upstream diff contains .java files.
                       Only use this when those changes have been reviewed and do
                       not need porting to the C# library.
  --skip-proto-check   Continue even when the upstream diff contains .proto files.
  --dry-run            Run every read-only step - version lookups, repository
                       checks, the upstream diff gates and the upstream clone -
                       report what would happen, then stop before the first
                       change to the working tree. Nothing is copied, generated,
                       committed, pushed or released. On a branch other than a
                       clean main the usual hard checks become warnings, so a dry
                       run works from a feature branch.
  -h, --help           Show this help and exit.

Environment variables:
  GITHUB_TOKEN             GitHub token used for the api calls and to push the branch.
  GITHUB_REPOSITORY        owner/name of the repository to open the PR against. Set
                           automatically by GitHub Actions; falls back to the origin
                           remote, so a fork releases to itself.
  UPSTREAM_REPOSITORY      Repository the metadata comes from
                           (default google/libphonenumber).
  NUGET_PACKAGE_ID         Package whose published version is compared against
                           the upstream release (default libphonenumber-csharp).
  NUGET_EXTENSIONS_PACKAGE_ID
                           Helper package of C#-idiomatic additions beyond the java
                           port, linked from the release notes
                           (default <NUGET_PACKAGE_ID>.extensions).
  SKIP_JAVA_CHECK          Same as --skip-java-check (true/1/yes).
  SKIP_PROTO_CHECK         Same as --skip-proto-check (true/1/yes).
  DRY_RUN                  Same as --dry-run (true/1/yes).
  UPSTREAM_TAG             Use this upstream tag (e.g. v9.0.33) instead of asking
                           github for the latest release. Mainly for dry runs.
  DEPLOYED_VERSION         Use this published version (e.g. 9.0.32) instead of
                           asking nuget.org. Mainly for dry runs - together with
                           UPSTREAM_TAG it replays any historical release pair.
  EXPECTED_MAJOR_VERSION   Upstream major version this port tracks (default 9).

Examples:
  # what would the nightly run do right now?
  github-actions-metadata-update.sh --dry-run

  # replay a release that changed java files, with the override in place
  UPSTREAM_TAG=v9.0.33 DEPLOYED_VERSION=9.0.32 \
      github-actions-metadata-update.sh --dry-run --skip-java-check
EOF
}

SCRIPT_DIR=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
# shellcheck source=./github-release-helpers.sh
source "${SCRIPT_DIR}/github-release-helpers.sh"

GITHUB_TOKEN="${GITHUB_TOKEN:-}"
SKIP_JAVA_CHECK="${SKIP_JAVA_CHECK:-false}"
SKIP_PROTO_CHECK="${SKIP_PROTO_CHECK:-false}"
DRY_RUN="${DRY_RUN:-false}"
UPSTREAM_TAG="${UPSTREAM_TAG:-}"
DEPLOYED_VERSION="${DEPLOYED_VERSION:-}"
EXPECTED_MAJOR_VERSION="${EXPECTED_MAJOR_VERSION:-9}"

while [ $# -gt 0 ]; do
    case "$1" in
        --skip-java-check) SKIP_JAVA_CHECK=true ;;
        --skip-proto-check) SKIP_PROTO_CHECK=true ;;
        --dry-run) DRY_RUN=true ;;
        -h | --help)
            usage
            exit 0
            ;;
        -*)
            usage >&2
            fail ${EXIT_USAGE} "unknown option: $1"
            ;;
        *) GITHUB_TOKEN="$1" ;;
    esac
    shift
done

if isTrue "${DRY_RUN}"; then
    log "dry run: no files will be changed, nothing will be committed, pushed or released"
    if [ -z "${GITHUB_TOKEN}" ]; then
        warn "no github token, api calls will be unauthenticated and subject to a much lower rate limit"
    fi
elif [ -z "${GITHUB_TOKEN}" ]; then
    usage >&2
    fail ${EXIT_USAGE} "GitHub token required"
fi

for tool in curl jq git; do
    if ! command -v "${tool}" &>/dev/null; then
        fail ${EXIT_MISSING_PREREQUISITE} "${tool} required"
    fi
done

# Only needed once the script starts generating, which a dry run never reaches - report
# them there rather than refusing to run.
for tool in javac java; do
    if ! command -v "${tool}" &>/dev/null; then
        if isTrue "${DRY_RUN}"; then
            warn "${tool} not found, a real run would stop here"
        else
            fail ${EXIT_MISSING_PREREQUISITE} "${tool} required"
        fi
    fi
done

GITHUB_ACTION_WORKING_DIRECTORY=$(pwd)

# Which repository this run targets. Actions sets GITHUB_REPOSITORY for us; when
# it is not set fall back to the origin remote, so a fork or a scratch clone
# releases to itself instead of to the upstream project.
resolveRepository() {
    local url

    if [ -n "${GITHUB_REPOSITORY:-}" ]; then
        echo "${GITHUB_REPOSITORY}"
        return 0
    fi

    url=$(git remote get-url origin 2>/dev/null || true)
    url="${url%.git}"

    case "${url}" in
        *github.com[:/]*)
            echo "${url##*github.com}" | sed 's|^[:/]*||'
            ;;
        *) return 1 ;;
    esac
}

getLatestGitHubRelease() {
    ghApi "https://api.github.com/repos/$1/releases/latest" | jq -er '.tag_name'
}

# The flat container index is specified as a list of versions, not a sorted one,
# so pick the highest stable version rather than trusting document order.
getLatestNugetRelease() {
    local packageId
    packageId=$(toLower "$1")

    curl --fail --silent --show-error --location --retry 3 --retry-delay 5 \
        "https://api.nuget.org/v3-flatcontainer/${packageId}/index.json" \
        | jq -er '.versions[] | select(test("-") | not)' \
        | sort -V \
        | tail -n 1
}

if [ -n "${UPSTREAM_TAG}" ]; then
    UPSTREAM_GITHUB_RELEASE_TAG="${UPSTREAM_TAG}"
    log "${UPSTREAM_REPOSITORY} release overridden to ${UPSTREAM_GITHUB_RELEASE_TAG}"
else
    UPSTREAM_GITHUB_RELEASE_TAG=$(getLatestGitHubRelease "${UPSTREAM_REPOSITORY}")
    log "${UPSTREAM_REPOSITORY} latest release is ${UPSTREAM_GITHUB_RELEASE_TAG}"
fi

if [ -n "${DEPLOYED_VERSION}" ]; then
    DEPLOYED_NUGET_TAG="${DEPLOYED_VERSION}"
    log "${NUGET_PACKAGE_ID} version overridden to ${DEPLOYED_NUGET_TAG}"
else
    DEPLOYED_NUGET_TAG=$(getLatestNugetRelease "${NUGET_PACKAGE_ID}")
    log "${NUGET_PACKAGE_ID} latest release is ${DEPLOYED_NUGET_TAG}"
fi

if [[ ! "${UPSTREAM_GITHUB_RELEASE_TAG}" =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    fail 1 "unexpected upstream release tag: ${UPSTREAM_GITHUB_RELEASE_TAG}"
fi

if [[ ! "${DEPLOYED_NUGET_TAG}" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
    fail 1 "unexpected deployed nuget version: ${DEPLOYED_NUGET_TAG}"
fi

UPSTREAM_VERSION="${UPSTREAM_GITHUB_RELEASE_TAG#v}"
UPSTREAM_MAJOR_VERSION="${UPSTREAM_VERSION%%.*}"

if [ "${UPSTREAM_MAJOR_VERSION}" != "${EXPECTED_MAJOR_VERSION}" ]; then
    fail ${EXIT_NEEDS_ATTENTION} \
        "major version update: upstream is ${UPSTREAM_GITHUB_RELEASE_TAG}, this port tracks ${EXPECTED_MAJOR_VERSION}.x"
fi

if [ "${DEPLOYED_NUGET_TAG}" = "${UPSTREAM_VERSION}" ]; then
    log "versions match, new release not required"
    exit 0
fi

# Nothing to do when the published package is already ahead of upstream, which
# happens after a C# only patch release.
OLDEST_VERSION=$(printf '%s\n%s\n' "${UPSTREAM_VERSION}" "${DEPLOYED_NUGET_TAG}" | sort -V | head -n 1)
if [ "${OLDEST_VERSION}" = "${UPSTREAM_VERSION}" ]; then
    log "deployed version ${DEPLOYED_NUGET_TAG} is ahead of upstream ${UPSTREAM_VERSION}, new release not required"
    exit 0
fi

# The checkout this script runs in is the one that gets committed and pushed, so
# it is the one that has to be on a clean main.
cd "${GITHUB_ACTION_WORKING_DIRECTORY}"

if [ ! -d resources ] || [ ! -f lib/DumpLocale.java ]; then
    fail 1 "must be run from the root of the repository (no resources/ and lib/DumpLocale.java here)"
fi

GITHUB_REPOSITORY=$(resolveRepository) \
    || fail 1 "could not determine the target repository, set GITHUB_REPOSITORY to owner/name"

if [[ ! "${GITHUB_REPOSITORY}" =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]]; then
    fail 1 "unexpected target repository: ${GITHUB_REPOSITORY}"
fi

log "target repository is ${GITHUB_REPOSITORY}"

BRANCH="metadata-update/${UPSTREAM_GITHUB_RELEASE_TAG}"

# Which half of the flow this run is; an open PR is the only state either half depends on.
REFRESHING_PR_NUMBER=""
REFRESHING_PR_NODE_ID=""
if ! isTrue "${DRY_RUN}"; then
    OPEN_PRS=$(ghApi "https://api.github.com/repos/${GITHUB_REPOSITORY}/pulls?state=open&base=main&head=${GITHUB_REPOSITORY%%/*}:${BRANCH}")
    REFRESHING_PR_NUMBER=$(jq -r '.[0].number // empty' <<<"${OPEN_PRS}")
    REFRESHING_PR_NODE_ID=$(jq -r '.[0].node_id // empty' <<<"${OPEN_PRS}")

    if [ -n "${REFRESHING_PR_NUMBER}" ]; then
        log "PR #${REFRESHING_PR_NUMBER} for ${UPSTREAM_GITHUB_RELEASE_TAG} was not merged by hand, so this run regenerates it and enables auto-merge"
    fi
fi

# A dry run changes nothing, so neither of these is dangerous there - downgrade
# them to warnings so the pipeline can be exercised from a feature branch.
requireRepositoryState() {
    if isTrue "${DRY_RUN}"; then
        warn "$1 (ignored for the dry run)"
    else
        fail 1 "$1"
    fi
}

if [ "$(git branch --show-current)" != "main" ]; then
    requireRepositoryState "must be on main branch"
fi

if [ -n "$(git status --porcelain)" ]; then
    requireRepositoryState "working directory is not clean"
fi

WORK_DIR=$(mktemp -d)
cleanup() {
    rm -rf "${WORK_DIR}"
}
trap cleanup EXIT

# Cloning upstream is safe in a dry run too: it only writes to the temporary directory.
#
# blob:none keeps the second fetch below cheap: the file list needs only the two commits' trees,
# and the checkout of the release tag fetches the blobs it needs as it goes.
UPSTREAM_CLONE="${WORK_DIR}/libphonenumber"
git -c advice.detachedHead=false clone --quiet --depth 1 --filter=blob:none --branch "${UPSTREAM_GITHUB_RELEASE_TAG}" \
    "https://github.com/${UPSTREAM_REPOSITORY}.git" "${UPSTREAM_CLONE}"

git -C "${UPSTREAM_CLONE}" fetch --quiet --depth 1 --filter=blob:none --no-tags origin \
    "+refs/tags/v${DEPLOYED_NUGET_TAG}:refs/tags/v${DEPLOYED_NUGET_TAG}" \
    || fail 1 "could not fetch v${DEPLOYED_NUGET_TAG} from ${UPSTREAM_REPOSITORY} to diff against"

# Every file that differs between the release this port last shipped and the one it is about to
# ship, read from the clone rather than github's compare api: that api returns at most 300 files,
# so a large release would have reached the gates below with the rest of the list silently cut
# off. A tree diff has no cap and needs no history between the two tags.
#
# --no-renames reports a rename as the old and the new path, so a .java file moved or deleted is
# still a .java path in the list, and diffing by object id needs no blobs. -z, then NUL to
# newline, stops git quoting an unusual path ("a\nb.java") into something that no longer ends in
# .java; a newline inside a name only splits it into extra lines, which can over-match the gates
# but not under-match them.
FILES=$(git -C "${UPSTREAM_CLONE}" diff --name-only --no-renames -z \
    "refs/tags/v${DEPLOYED_NUGET_TAG}" HEAD | tr '\0' '\n') \
    || fail 1 "could not list the files changed between v${DEPLOYED_NUGET_TAG} and ${UPSTREAM_GITHUB_RELEASE_TAG}"

if [ -z "${FILES}" ]; then
    fail 1 "no changed files between v${DEPLOYED_NUGET_TAG} and ${UPSTREAM_GITHUB_RELEASE_TAG}"
fi

log "upstream diff v${DEPLOYED_NUGET_TAG}..${UPSTREAM_GITHUB_RELEASE_TAG}: $(wc -l <<<"${FILES}" | tr -d ' ') files"

JAVA_FILES=$(grep -E '\.java$' <<<"${FILES}" || true)
if [ -n "${JAVA_FILES}" ]; then
    printf 'upstream diff contains java files:\n%s\n' "${JAVA_FILES}"
    if isTrue "${SKIP_JAVA_CHECK}"; then
        warn "continuing anyway because --skip-java-check / SKIP_JAVA_CHECK is set"
    else
        fail ${EXIT_NEEDS_ATTENTION} \
            "has java files, automatic update not possible (re-run with --skip-java-check or SKIP_JAVA_CHECK=true to override)"
    fi
fi

PROTO_FILES=$(grep -E '\.proto$' <<<"${FILES}" || true)
if [ -n "${PROTO_FILES}" ]; then
    printf 'upstream diff contains proto files:\n%s\n' "${PROTO_FILES}"
    if isTrue "${SKIP_PROTO_CHECK}"; then
        warn "continuing anyway because --skip-proto-check / SKIP_PROTO_CHECK is set"
    else
        fail ${EXIT_NEEDS_ATTENTION} \
            "has proto files, automatic update not possible (re-run with --skip-proto-check or SKIP_PROTO_CHECK=true to override)"
    fi
fi

# resources/metadata/ is ~1300 per-calling-code csv files (ranges, examples, operators,
# shortcodes, ...) that upstream generates for its own tooling, about 72 MiB of the 87 MiB
# resources/ used to weigh. Nothing in this port reads them: the build generates its binary
# metadata from PhoneNumberMetadata.xml and friends, and the geocoding, carrier, timezone and
# locale tables come from their own directories. They were only ever committed here because this
# script copied the whole upstream directory in one go.
UPSTREAM_RESOURCES_EXCLUDES=(metadata)

UPSTREAM_RESOURCES="${UPSTREAM_CLONE}/resources"
if [ -z "$(ls -A "${UPSTREAM_RESOURCES}" 2>/dev/null)" ]; then
    fail 1 "upstream resources directory is missing or empty"
fi

# resources/ is copied verbatim, so it may hold only regular files and directories. A symlink
# would land in resources/ as a link to wherever upstream pointed it - and the build, the sync
# commit and the NuGet package would all read or record that target, not upstream's data - and a
# fifo or device node has no business in data files at all. Checked here, before the dry-run exit,
# so a dry run reports it too; find does not follow links, so this also catches resources/ itself
# being one. The excluded directories are checked as well: they are copied before they are removed.
UNEXPECTED_ENTRIES=$(cd "${UPSTREAM_CLONE}" && find resources ! -type f ! -type d -print) \
    || fail 1 "could not inspect the upstream resources directory"
if [ -n "${UNEXPECTED_ENTRIES}" ]; then
    fail ${EXIT_NEEDS_ATTENTION} \
        "upstream ${UPSTREAM_GITHUB_RELEASE_TAG} resources contain entries that are neither regular files nor directories (symlinks, fifos, ...), refusing to copy them:
${UNEXPECTED_ENTRIES}"
fi

# Everything past this point writes to the working tree or to github.
if isTrue "${DRY_RUN}"; then
    log ""
    log "dry run complete, a real run would now:"
    log "  - replace ${GITHUB_ACTION_WORKING_DIRECTORY}/resources with $(find "${UPSTREAM_RESOURCES}" -type f | wc -l | tr -d ' ') files from ${UPSTREAM_GITHUB_RELEASE_TAG}, less ${UPSTREAM_RESOURCES_EXCLUDES[*]}/"
    log "  - regenerate resources/locale/country_names.txt with $(java -version 2>&1 | head -n 1 || echo 'the local jdk')"
    log "  - add a CHANGELOG.md entry for ${UPSTREAM_GITHUB_RELEASE_TAG}"
    log "  - commit \"feat: automatic upgrade to ${UPSTREAM_GITHUB_RELEASE_TAG}\" on ${BRANCH} and push it"
    log "  - open a PR from ${BRANCH} into main for review, leaving auto-merge off"
    log "  - if nobody merges it, a later run regenerates that branch and enables auto-merge as a backstop"
    log "  - on merge, finalize-metadata-release.sh creates release ${UPSTREAM_GITHUB_RELEASE_TAG} and dispatches ${PUBLISH_WORKFLOW}"
    exit 0
fi

# Commit as the account GITHUB_TOKEN belongs to; <id>+<login>@users.noreply.github.com is the form
# github resolves back to it. Below the dry-run exit (no token there), above anything destructive.
SYNC_ACCOUNT=$(ghApi "https://api.github.com/user" \
    | jq -er 'if (.login | type) == "string" and (.id | type) == "number" then "\(.login)\t\(.id)" else error("no login/id") end') \
    || fail ${EXIT_MISSING_PREREQUISITE} "could not resolve the account GITHUB_TOKEN belongs to, so the sync commit could not be attributed to it"

IFS=$'\t' read -r SYNC_LOGIN SYNC_ID <<<"${SYNC_ACCOUNT}"

# finalize_metadata_release.yml gates the release on this exact login, so a token reissued to
# another account would sync and merge perfectly and then never release anything.
RELEASE_BOT_LOGIN="libphonenumber-csharp-bot"
if [ "${SYNC_LOGIN}" != "${RELEASE_BOT_LOGIN}" ]; then
    fail ${EXIT_MISSING_PREREQUISITE} "GITHUB_TOKEN belongs to ${SYNC_LOGIN}, but finalize_metadata_release.yml only releases PRs opened by ${RELEASE_BOT_LOGIN} - update that workflow's gate before pointing this at another account"
fi

METADATA_COMMIT_AUTHOR_NAME="${SYNC_LOGIN}"
METADATA_COMMIT_AUTHOR_EMAIL="${SYNC_ID}+${SYNC_LOGIN}@users.noreply.github.com"
# Git author names, not logins, matched in full: dependabot commits as "dependabot[bot]".
CHANGELOG_FOLD_IGNORED_AUTHORS="${METADATA_COMMIT_AUTHOR_NAME}|dependabot[bot]"
log "committing as ${METADATA_COMMIT_AUTHOR_NAME} <${METADATA_COMMIT_AUTHOR_EMAIL}>"

rm -rf "${GITHUB_ACTION_WORKING_DIRECTORY:?}/resources"
mkdir -p "${GITHUB_ACTION_WORKING_DIRECTORY}/resources"
# -P never dereferences a link; the check above already refused any, this is only belt and braces.
cp -RP "${UPSTREAM_RESOURCES}/." "${GITHUB_ACTION_WORKING_DIRECTORY}/resources/"

# Upstream directories this port does not read, dropped again right after the copy. Kept as an
# exclusion list rather than an allow-list on purpose: a copy-everything-then-remove keeps
# resources/ a verbatim mirror of upstream apart from these named exceptions, so anything new
# upstream adds arrives on its own and is visible in the sync PR's diff. An allow-list would
# silently drop it instead, and a file this port needs going missing is the worse failure.
for excluded in "${UPSTREAM_RESOURCES_EXCLUDES[@]}"; do
    rm -rf "${GITHUB_ACTION_WORKING_DIRECTORY:?}/resources/${excluded:?}"
done

# Generate into the temporary directory first, so a failure part way through can
# never leave a truncated country_names.txt or a stray DumpLocale.class behind for
# `git add -A` to pick up. This has to run after the resources/ replacement above,
# which wipes the directory this writes into: the locale data is generated from the
# local jdk rather than copied from upstream.
cd "${GITHUB_ACTION_WORKING_DIRECTORY}/lib"
javac -d "${WORK_DIR}/classes" DumpLocale.java
java -cp "${WORK_DIR}/classes" DumpLocale >"${WORK_DIR}/country_names.txt"

if [ ! -s "${WORK_DIR}/country_names.txt" ]; then
    fail 1 "DumpLocale produced no output"
fi

mkdir -p "${GITHUB_ACTION_WORKING_DIRECTORY}/resources/locale"
mv "${WORK_DIR}/country_names.txt" "${GITHUB_ACTION_WORKING_DIRECTORY}/resources/locale/country_names.txt"

cd "${GITHUB_ACTION_WORKING_DIRECTORY}"
if [ -z "$(git status --porcelain)" ]; then
    log "no changes after metadata sync, new release not required"
    exit 0
fi

# Record this release in CHANGELOG.md in the same commit as the metadata sync, rather than as a
# separate PR once the tag exists: the version number is already known here (it's
# UPSTREAM_GITHUB_RELEASE_TAG itself - this port tracks upstream's version 1:1), so there is
# nothing to guess. The finalize step (finalize-metadata-release.sh) only tags and releases an
# existing commit; it can't push a follow-up commit of its own; and main requires status checks a
# direct push could never satisfy - the same reason this script opens a PR instead of pushing
# directly (see the file-level comment above). Doing it here keeps everything in the one PR.
CHANGELOG_FILE="${GITHUB_ACTION_WORKING_DIRECTORY}/CHANGELOG.md"
if [ -f "${CHANGELOG_FILE}" ] && grep -qF '<!-- next-entry -->' "${CHANGELOG_FILE}"; then
    # Folds into the previous changelog entry when nobody but the bots has landed anything since
    # the last release; .claude/skills/syncing-upstream-metadata/reference/changelog-and-release-internals.md says why.
    METADATA_ONLY=true
    if isTrue "$(git rev-parse --is-shallow-repository)"; then
        warn "the checkout is shallow, so the commits since v${DEPLOYED_NUGET_TAG} cannot be read; treating this release as more than a metadata sync"
        METADATA_ONLY=false
    elif git rev-parse -q --verify "v${DEPLOYED_NUGET_TAG}" >/dev/null \
        && git merge-base --is-ancestor "v${DEPLOYED_NUGET_TAG}" HEAD 2>/dev/null; then
        # Co-authored-by is read as well as the author: a squash merge records only the PR's
        # author, so a human fix pushed onto a dependabot PR would otherwise fold away.
        #
        # Exact full-name lookup, and %h leads so a tab in an author name cannot shift it.
        SUBSTANTIVE_COMMITS=$(git log --no-merges \
            --format='%h%x09%an%x1f%(trailers:key=Co-authored-by,valueonly,separator=%x1f)' \
            "v${DEPLOYED_NUGET_TAG}..HEAD" \
            | awk -F'\t' -v ignored="${CHANGELOG_FOLD_IGNORED_AUTHORS}" '
                BEGIN {
                    count = split(ignored, names, "|")
                    for (i = 1; i <= count; i++) {
                        if (names[i] != "") ignore[tolower(names[i])] = 1
                    }
                }
                {
                    hash = $1
                    people = substr($0, index($0, "\t") + 1)
                    total = split(people, who, "\037")
                    for (i = 1; i <= total; i++) {
                        name = who[i]
                        sub(/ *<[^<>]*>$/, "", name)
                        if (name == "") continue
                        if (!(tolower(name) in ignore)) {
                            print hash
                            next
                        }
                    }
                }')

        if [ -n "${SUBSTANTIVE_COMMITS}" ]; then
            METADATA_ONLY=false
            log "release includes work beyond the metadata sync:"
            # One argument per line: printf would consume the format once and indent only the first.
            while IFS= read -r commit; do
                [ -n "${commit}" ] && git log --no-walk --format='  %h %s' "${commit}"
            done <<<"${SUBSTANTIVE_COMMITS}"
        fi
    else
        # Fail closed: better to give this release its own entry than to silently fold real changes
        # away as if they never happened because the history needed to check wasn't there.
        warn "could not reach v${DEPLOYED_NUGET_TAG} from HEAD to check for work beyond the metadata sync; is the checkout shallow?"
        METADATA_ONLY=false
    fi

    CHANGELOG_NOTES_FILE=""
    SYNC_PR_PLACEHOLDER=""
    if ! isTrue "${METADATA_ONLY}"; then
        # Not foldable: the entry is github's own generated release notes for this tag, so it lists
        # what the release page will. They cannot include this sync's own PR yet, so its line is
        # added here; the PR number is known now when refreshing, else filled in after opening.
        CHANGELOG_NOTES_FILE="${WORK_DIR}/release-notes.md"
        generateReleaseNotes "${GITHUB_REPOSITORY}" "${UPSTREAM_GITHUB_RELEASE_TAG}" main "v${DEPLOYED_NUGET_TAG}" \
            >"${CHANGELOG_NOTES_FILE}" \
            || fail 1 "could not generate release notes for ${UPSTREAM_GITHUB_RELEASE_TAG} since v${DEPLOYED_NUGET_TAG}"
        SYNC_PR_PLACEHOLDER="@@SYNC_PR@@"
        SYNC_NOTE_LINE="* feat: automatic upgrade to ${UPSTREAM_GITHUB_RELEASE_TAG} by @${SYNC_LOGIN} in https://github.com/${GITHUB_REPOSITORY}/pull/${REFRESHING_PR_NUMBER:-${SYNC_PR_PLACEHOLDER}}"
        awk -v line="${SYNC_NOTE_LINE}" '
            /^\* / { last = NR }
            { rows[NR] = $0 }
            END {
                for (i = 1; i <= NR; i++) { print rows[i]; if (i == last) print line }
                if (!last) print line
            }' "${CHANGELOG_NOTES_FILE}" >"${CHANGELOG_NOTES_FILE}.new"
        mv "${CHANGELOG_NOTES_FILE}.new" "${CHANGELOG_NOTES_FILE}"
    fi

    bash "${SCRIPT_DIR}/update-changelog.sh" "${CHANGELOG_FILE}" "${GITHUB_REPOSITORY}" "${UPSTREAM_REPOSITORY}" \
        "v${DEPLOYED_NUGET_TAG}" "${UPSTREAM_GITHUB_RELEASE_TAG}" "${METADATA_ONLY}" "$(date -u +%F)" "${CHANGELOG_NOTES_FILE}"
else
    warn "CHANGELOG.md missing or missing the '<!-- next-entry -->' marker, skipping changelog update"
fi

git checkout -b "${BRANCH}"
git add -A
git -c user.email="${METADATA_COMMIT_AUTHOR_EMAIL}" -c user.name="${METADATA_COMMIT_AUTHOR_NAME}" \
    commit -m "feat: automatic upgrade to ${UPSTREAM_GITHUB_RELEASE_TAG}"

# Force is safe: this branch carries nothing but this automation's own PRs, and overwriting it is
# the point rather than a side effect.
git push --force origin "HEAD:refs/heads/${BRANCH}"



if [ -n "${REFRESHING_PR_NUMBER}" ]; then
    PR_NUMBER="${REFRESHING_PR_NUMBER}"
    PR_NODE_ID="${REFRESHING_PR_NODE_ID}"
    log "refreshed PR #${PR_NUMBER} with a newly generated ${UPSTREAM_GITHUB_RELEASE_TAG} sync"
else
    PR_BODY=$(cat <<EOF
Syncs \`resources/\` from [${UPSTREAM_REPOSITORY} ${UPSTREAM_GITHUB_RELEASE_TAG}](https://github.com/${UPSTREAM_REPOSITORY}/releases/tag/${UPSTREAM_GITHUB_RELEASE_TAG}), regenerates \`resources/locale/country_names.txt\`, and records the release in \`CHANGELOG.md\`.

**Review and merge this when you are happy with it** - that is the intended way for a metadata release to ship.

If it is still open at the next daily [create_new_release_on_new_metadata_update.yml](.github/workflows/create_new_release_on_new_metadata_update.yml) run, that run regenerates this branch from ${UPSTREAM_GITHUB_RELEASE_TAG} and turns auto-merge on, so a sync is never left stalled because nobody was around. Don't push fixes to this branch - that regeneration force-pushes over anything else that is there, deliberately: the commit that merges is always one this automation just built.

On merge, [finalize_metadata_release.yml](.github/workflows/finalize_metadata_release.yml) tags the merge commit, creates the GitHub release, and dispatches the NuGet publish.
EOF
    )

    PR_RESPONSE=$(jq -n --arg title "feat: automatic upgrade to ${UPSTREAM_GITHUB_RELEASE_TAG}" \
        --arg head "${BRANCH}" --arg base "main" --arg body "${PR_BODY}" \
        '{title: $title, head: $head, base: $base, body: $body}' \
        | ghApi -X POST --data @- "https://api.github.com/repos/${GITHUB_REPOSITORY}/pulls")

    PR_NUMBER=$(jq -er '.number' <<<"${PR_RESPONSE}")
    PR_NODE_ID=$(jq -er '.node_id' <<<"${PR_RESPONSE}")
    # The changelog entry lists this PR, whose number did not exist until now.
    if [ -n "${SYNC_PR_PLACEHOLDER:-}" ] && grep -qF "${SYNC_PR_PLACEHOLDER}" "${CHANGELOG_FILE}"; then
        sed -i "s|/pull/${SYNC_PR_PLACEHOLDER}|/pull/${PR_NUMBER}|" "${CHANGELOG_FILE}"
        git add "${CHANGELOG_FILE}"
        git -c user.email="${METADATA_COMMIT_AUTHOR_EMAIL}" -c user.name="${METADATA_COMMIT_AUTHOR_NAME}" \
            commit --amend --no-edit
        git push --force origin "HEAD:refs/heads/${BRANCH}"
    fi
    # Auto-merge stays off: this PR is for a person to read and merge.
    log "opened PR #${PR_NUMBER} for ${UPSTREAM_GITHUB_RELEASE_TAG} with auto-merge off; a later run arms it if nobody merges it first"
    exit 0
fi

# Immediately after the force-push, which is the only moment github accepts it - see armAutoMerge.
AUTOMERGE_ERROR=$(armAutoMerge "${PR_NODE_ID}")
if [ -z "${AUTOMERGE_ERROR}" ]; then
    log "enabled auto-merge on PR #${PR_NUMBER}; it merges once its required checks pass"
else
    # Fatal rather than a warning: this runs daily, so a permanent failure would otherwise loop
    # silently, burning a build a day on a release that never ships while every run reports green.
    warn "the PR is still valid, it just needs a merge by hand once its checks pass"
    fail 1 "could not enable auto-merge on PR #${PR_NUMBER}: ${AUTOMERGE_ERROR}"
fi

#! /bin/bash
# lib/github-actions-metadata-update.sh - the daily sync that decides whether a release happens.
#
# Covered here: the option parsing, and every gate up to the end of a dry run - whether there is a
# release to make at all, and whether the upstream diff is one an unattended run may ship. Both
# version lookups are overridable (UPSTREAM_TAG, DEPLOYED_VERSION), and upstream itself is a small
# local repository (see fakeUpstream in helpers.sh), so nothing here makes a request.
#
# Not covered here: what a real run does after that - the copy, the locale regeneration, the commit
# and the push - which needs a token. The syncing-upstream-metadata skill documents that part.

sync() { # [args...]
    runScript github-actions-metadata-update.sh "$@"
}

# Both lookups pinned, so nothing before the gates needs a network. 9.0.39 -> v9.0.40 is the normal
# shape: upstream one release ahead of what is published.
syncWithVersions() { # <upstream-tag> <deployed-version> [args...]
    local upstream="$1" deployed="$2"
    shift 2
    run env UPSTREAM_TAG="${upstream}" DEPLOYED_VERSION="${deployed}" \
        bash "${REPO_ROOT}/lib/github-actions-metadata-update.sh" "$@"
}

test_help_exits_zero() {
    sync --help
    assertStatus 0
    assertOutputContains "Usage: github-actions-metadata-update.sh"
    assertOutputContains "--dry-run"
}

test_rejects_an_unknown_option() {
    sync --no-such-option
    assertStatus 2
    assertOutputContains "unknown option: --no-such-option"
}

test_requires_a_token_outside_a_dry_run() {
    GITHUB_TOKEN="" sync
    assertStatus 2
    assertOutputContains "GitHub token required"
}

test_a_dry_run_needs_no_token() {
    # A maintainer asking "what would tonight's run do?" should not have to mint a token; the run
    # warns about the rate limit instead.
    GITHUB_TOKEN="" UPSTREAM_TAG=v9.0.40 DEPLOYED_VERSION=9.0.40 \
        run bash "${REPO_ROOT}/lib/github-actions-metadata-update.sh" --dry-run
    assertStatus 0
    assertOutputContains "dry run"
    assertOutputContains "versions match, new release not required"
}

test_reports_matching_versions_as_nothing_to_do() {
    syncWithVersions v9.0.40 9.0.40 --dry-run
    assertStatus 0
    assertOutputContains "versions match, new release not required"
}

test_reports_a_published_version_ahead_of_upstream_as_nothing_to_do() {
    # What a C#-only patch release leaves behind: 9.0.40.1 published against upstream v9.0.40.
    syncWithVersions v9.0.40 9.0.41 --dry-run
    assertStatus 0
    assertOutputContains "is ahead of upstream"
    assertOutputNotContains "dry run complete"
}

test_stops_on_an_upstream_major_version_bump() {
    # A major bump is a porting project, not a metadata sync; exit 4 is EXIT_NEEDS_ATTENTION and the
    # workflow surfaces it rather than opening a PR.
    syncWithVersions v10.0.0 9.0.40 --dry-run
    assertStatus 4
    assertOutputContains "major version update: upstream is v10.0.0, this port tracks 9.x"
}

test_the_expected_major_version_is_overridable() {
    # The same gate has to let the bump through once a human has decided to track it.
    run env UPSTREAM_TAG=v10.0.0 DEPLOYED_VERSION=9.0.40 EXPECTED_MAJOR_VERSION=10 \
        bash "${REPO_ROOT}/lib/github-actions-metadata-update.sh" --dry-run
    assertOutputNotContains "major version update"
    if [ "${RUN_STATUS}" = "4" ]; then
        failTest "EXPECTED_MAJOR_VERSION=10 should let a v10 upstream release through: ${RUN_OUTPUT}"
    fi
}

test_rejects_an_upstream_tag_that_is_not_a_release_version() {
    syncWithVersions "refs/heads/master" 9.0.40 --dry-run
    assertStatus 1
    assertOutputContains "unexpected upstream release tag: refs/heads/master"
}

test_rejects_a_published_version_that_is_not_a_version() {
    # getLatestNugetRelease answering with something unexpected must stop the run, not be compared.
    syncWithVersions v9.0.40 "not-a-version" --dry-run
    assertStatus 1
    assertOutputContains "unexpected deployed nuget version: not-a-version"
}

test_must_be_run_from_the_repository_root() {
    # The checkout it runs in is the one that gets committed, so a wrong working directory has to
    # stop it before anything is written.
    mkdir -p elsewhere
    cd elsewhere || failTest "could not enter the scratch directory"
    syncWithVersions v9.0.40 9.0.39 --dry-run
    assertStatus 1
    assertOutputContains "must be run from the root of the repository"
}

# Runs a dry run from a fake checkout against a fake upstream whose v9.0.40 adds these paths. A dry
# run goes through every gate and then stops, saying what it would do, so "dry run complete" is how a
# test sees that the gates let a release through.
syncAgainstDiff() { # <changed-path>... [-- args...]
    local paths=()
    while [ $# -gt 0 ] && [ "$1" != "--" ]; do
        paths+=("$1")
        shift
    done
    [ $# -eq 0 ] || shift
    # The + form because bash before 4.4 calls an empty array unbound under `set -u`.
    fakeUpstream ${paths[@]+"${paths[@]}"}
    syncAgainstUpstream "$@"
}

# The same, against whatever repository the test has already set up in UPSTREAM_DIR.
syncAgainstUpstream() { # [args...]
    fakeRepositoryRoot
    stubNetwork
    syncWithVersions v9.0.40 9.0.39 --dry-run "$@"
}

assertPassedTheGates() {
    assertStatus 0
    assertOutputContains "dry run complete, a real run would now:"
}

assertStoppedByTheGates() { # <expected-status>
    assertStatus "$1"
    assertOutputNotContains "dry run complete"
}

test_reports_the_release_it_would_cut() {
    # What a run announces before it starts changing anything: both overridden versions and the
    # repository it resolved.
    syncAgainstDiff "resources/PhoneNumberMetadata.xml"
    assertOutputContains "google/libphonenumber release overridden to v9.0.40"
    assertOutputContains "libphonenumber-csharp version overridden to 9.0.39"
    # someone/their-fork comes from the fake checkout's origin remote: the runner clears
    # GITHUB_REPOSITORY, which resolveRepository would otherwise prefer, so this is the same on a
    # laptop and on a runner.
    assertOutputContains "target repository is someone/their-fork"
    assertOutputContains "upstream diff v9.0.39..v9.0.40: 1 files"
    assertPassedTheGates
}

# The .java / .proto gate: the one piece of this script that decides whether an unattended release
# can ship a metadata bump whose Java side may need porting by hand.

test_stops_when_the_upstream_diff_contains_java_files() {
    syncAgainstDiff \
        "resources/PhoneNumberMetadata.xml" \
        "java/libphonenumber/src/com/google/i18n/phonenumbers/PhoneNumberUtil.java"
    assertStoppedByTheGates 4
    assertOutputContains "upstream diff contains java files:"
    assertOutputContains "PhoneNumberUtil.java"
    assertOutputContains "automatic update not possible"
}

test_stops_when_the_upstream_diff_contains_proto_files() {
    syncAgainstDiff \
        "resources/PhoneNumberMetadata.xml" \
        "resources/phonemetadata.proto"
    assertStoppedByTheGates 4
    assertOutputContains "upstream diff contains proto files:"
    assertOutputContains "has proto files, automatic update not possible"
}

test_the_java_check_can_be_overridden() {
    syncAgainstDiff \
        "resources/PhoneNumberMetadata.xml" \
        "java/libphonenumber/src/com/google/i18n/phonenumbers/PhoneNumberUtilTest.java" \
        -- --skip-java-check
    assertOutputContains "continuing anyway because --skip-java-check"
    assertPassedTheGates
}

test_the_proto_check_can_be_overridden_by_environment() {
    SKIP_PROTO_CHECK=true syncAgainstDiff "resources/phonemetadata.proto"
    assertOutputContains "continuing anyway because --skip-proto-check"
    assertPassedTheGates
}

test_overriding_one_check_leaves_the_other_in_force() {
    syncAgainstDiff "java/Some.java" "resources/phonemetadata.proto" -- --skip-java-check
    assertStoppedByTheGates 4
    assertOutputContains "has proto files, automatic update not possible"
}

test_a_diff_with_only_metadata_passes_the_gates() {
    syncAgainstDiff \
        "resources/PhoneNumberMetadata.xml" \
        "resources/geocoding/en/44.txt"
    assertOutputNotContains "automatic update not possible"
    assertPassedTheGates
}

test_finds_a_java_file_in_a_very_large_diff() {
    # The list used to come from github's compare api, which stops at 300 files, so a .java file past
    # that point went unnoticed. This one sorts after 300 others.
    local paths=() i
    for i in $(seq 1 300); do
        paths+=("a/${i}.txt")
    done
    syncAgainstDiff "${paths[@]}" "java/PhoneNumberUtil.java"
    assertOutputContains "upstream diff v9.0.39..v9.0.40: 301 files"
    assertStoppedByTheGates 4
}

test_finds_a_java_file_renamed_to_something_else() {
    # git would report a rename under its new name alone, which no longer ends in .java.
    fakeUpstream "java/PhoneNumberUtil.java"
    upstreamTag v9.0.39
    git -C "${UPSTREAM_DIR}" mv java/PhoneNumberUtil.java java/PhoneNumberUtil.kt
    upstreamTag v9.0.40
    syncAgainstUpstream
    assertStoppedByTheGates 4
    assertOutputContains "java/PhoneNumberUtil.java"
}

test_stops_when_nothing_changed_between_the_releases() {
    # Two tags on the same content: cutting a release off that would be worse than stopping.
    syncAgainstDiff
    assertStoppedByTheGates 1
    assertOutputContains "no changed files between v9.0.39 and v9.0.40"
}

test_stops_when_the_shipped_release_is_not_an_upstream_tag() {
    # With nothing to diff against, the gates cannot say anything about the new release.
    fakeUpstream "resources/PhoneNumberMetadata.xml"
    git -C "${UPSTREAM_DIR}" tag --delete v9.0.39 >/dev/null
    syncAgainstUpstream
    assertStoppedByTheGates 1
    assertOutputContains "could not fetch v9.0.39 from google/libphonenumber to diff against"
}

test_stops_when_upstream_resources_contain_a_symlink() {
    # resources/ is copied verbatim, so a link would be copied as a link to wherever it points.
    fakeUpstream "resources/PhoneNumberMetadata.xml"
    ln -s /etc/hostname "${UPSTREAM_DIR}/resources/link.txt"
    upstreamTag v9.0.40
    syncAgainstUpstream
    assertStoppedByTheGates 4
    assertOutputContains "neither regular files nor directories"
    assertOutputContains "resources/link.txt"
}

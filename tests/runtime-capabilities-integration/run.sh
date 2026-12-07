#!/bin/sh
# Run inside a C++ build environment. EASTL and EABase are caller-owned inputs.
set -eu
if [ "$#" -ne 2 ]; then
    echo 'usage: run.sh OUTPUT_DIRECTORY EASTL_AND_EABASE_PARENT' >&2
    exit 2
fi
fixture=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
runtime="$fixture/../../cs2.cpp/.net.cpp"
output=$1
dependencies=$2
mkdir -p "$output"
cxx=${CXX:-g++}

if "$cxx" -std=c++20 -I"$fixture/missing-provider" -I"$runtime" \
    -c "$fixture/missing-provider.cpp" -o "$output/missing-provider.o" \
    >"$output/missing-provider.log" 2>&1; then
    echo 'Missing provider unexpectedly compiled.' >&2
    exit 1
fi
grep -q 'custom runtime provider' "$output/missing-provider.log"

if "$cxx" -std=c++20 -fno-exceptions -fno-rtti \
    -DEA_COMPILER_HAS_INTTYPES \
    -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    -c "$fixture/unsupported-cast.cpp" -o "$output/unsupported-cast.o" \
    >"$output/unsupported-cast.log" 2>&1; then
    echo 'RTTI-dependent downcast unexpectedly compiled.' >&2
    exit 1
fi
grep -q 'RTTI' "$output/unsupported-cast.log"

if "$cxx" -std=c++20 -DEA_COMPILER_HAS_INTTYPES \
    -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    -c "$fixture/unsupported-helper.cpp" -o "$output/unsupported-helper.o" \
    >"$output/unsupported-helper.log" 2>&1; then
    echo 'Unsupported hosted console service unexpectedly compiled.' >&2
    exit 1
fi
grep -q 'requires HE_CPP_USE_STD_STRING=1' "$output/unsupported-helper.log"

"$cxx" -std=c++20 -fno-exceptions -fno-rtti \
    -DEA_COMPILER_HAS_INTTYPES -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
    -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    "$fixture/shared_ptr_smoke.cpp" -o "$output/shared-ptr"
"$output/shared-ptr"

"$cxx" -std=c++20 -DHE_CPP_TEST_HOST -I"$fixture/hosted" -I"$runtime" \
    "$fixture/smoke.cpp" -o "$output/hosted"
"$output/hosted"
result=0
"$output/hosted" fail || result=$?
test "$result" -eq 73

"$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST \
    -I"$fixture/hosted-no-unwind" -I"$runtime" \
    "$fixture/smoke.cpp" -o "$output/hosted-no-unwind"
"$output/hosted-no-unwind"

"$cxx" -std=c++20 -DHE_CPP_TEST_HOST \
    -I"$fixture/hosted" -I"$runtime" \
    "$fixture/services.cpp" -o "$output/hosted-services"
"$output/hosted-services"

# Guid preserves its process-local token sequence with every string provider;
# the freestanding runtime is single-threaded and must not require atomics.
for guid_mode in hosted custom freestanding; do
    guid_config=custom
    guid_flags="-fno-exceptions -fno-rtti -DHE_CPP_USE_STD_CHRONO=0 -DEA_COMPILER_HAS_INTTYPES -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0"
    if [ "$guid_mode" = hosted ]; then
        guid_config=hosted
        guid_flags="-DEA_COMPILER_HAS_INTTYPES"
    elif [ "$guid_mode" = freestanding ]; then
        guid_flags="$guid_flags -DHE_CPP_RUNTIME_HAS_HOSTED_SERVICES=0"
    fi
    "$cxx" -std=c++20 -DHE_CPP_TEST_HOST $guid_flags -I"$fixture/$guid_config" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        "$fixture/guid_smoke.cpp" "$dependencies/EASTL/source/allocator_eastl.cpp" -o "$output/guid-$guid_mode"
    "$output/guid-$guid_mode"
    result=0
    "$output/guid-$guid_mode" null || result=$?
    test "$result" -eq 73
done

"$cxx" -std=c++20 -DHE_CPP_TEST_HOST \
    -I"$fixture/hosted" -I"$runtime" \
    "$fixture/streams.cpp" "$fixture/streams-main.cpp" \
    "$runtime/system/io/memory-stream.cpp" \
    "$runtime/system/io/file-stream.cpp" \
    "$runtime/system/io/binary-reader.cpp" \
    "$runtime/system/io/binary-writer.cpp" \
    -o "$output/hosted-streams"
"$output/hosted-streams"

"$cxx" -std=c++20 -DHE_CPP_TEST_HOST \
    -I"$fixture/hosted" -I"$runtime" \
    "$fixture/hosted-file-access.cpp" "$runtime/system/io/file-stream.cpp" \
    -o "$output/hosted-file-access"
"$output/hosted-file-access" "$output" all

"$cxx" -std=c++20 -DHE_CPP_TEST_HOST -DHE_CPP_USE_HOSTED_FILE_SYSTEM=0 \
    -I"$fixture/hosted" -I"$runtime" \
    "$fixture/nohost-file-stream.cpp" \
    "$runtime/system/io/file-stream.cpp" \
    -o "$output/host-nohost-file-stream"
"$output/host-nohost-file-stream"

"$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST \
    -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
    -DEA_COMPILER_HAS_INTTYPES \
    -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    "$fixture/smoke.cpp" "$dependencies/EASTL/source/allocator_eastl.cpp" \
    "$dependencies/EASTL/source/hashtable.cpp" -o "$output/custom"
"$output/custom"
result=0
"$output/custom" fail >"$output/fatal.stdout" 2>"$output/fatal.stderr" || result=$?
test "$result" -eq 73
grep -q 'expected runtime failure' "$output/fatal.stderr"
result=0
"$output/custom" fail pointer >"$output/fatal-pointer.stdout" 2>"$output/fatal-pointer.stderr" || result=$?
test "$result" -eq 73
grep -q 'expected runtime failure' "$output/fatal-pointer.stderr"

"$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST \
    -DEA_COMPILER_HAS_INTTYPES -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
    -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    "$fixture/number_math_smoke.cpp" "$dependencies/EASTL/source/allocator_eastl.cpp" -o "$output/number-math"
"$output/number-math"

"$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST \
    -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
    -DEA_COMPILER_HAS_INTTYPES \
    -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    "$fixture/number_parse_smoke.cpp" "$dependencies/EASTL/source/allocator_eastl.cpp" \
    -o "$output/number-parse"
"$output/number-parse"

"$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST \
    -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
    -DEA_COMPILER_HAS_INTTYPES \
    -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    "$fixture/debug_fail.cpp" "$dependencies/EASTL/source/allocator_eastl.cpp" \
    -o "$output/debug-fail"
result=0
"$output/debug-fail" >"$output/debug-fail.stdout" 2>"$output/debug-fail.stderr" || result=$?
test "$result" -eq 73
grep -q 'debug failure' "$output/debug-fail.stderr"

"$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST \
    -DHE_CPP_USE_STD_CHRONO=0 \
    -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
    -DEA_COMPILER_HAS_INTTYPES \
    -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    "$fixture/services.cpp" "$dependencies/EASTL/source/allocator_eastl.cpp" \
    "$dependencies/EASTL/source/hashtable.cpp" -o "$output/custom-services"
"$output/custom-services"

"$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST \
    -DHE_CPP_USE_HOSTED_FILE_SYSTEM=0 \
    -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
    -DEA_COMPILER_HAS_INTTYPES \
    -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    "$fixture/streams.cpp" "$fixture/streams-main.cpp" \
    "$runtime/system/io/memory-stream.cpp" \
    "$runtime/system/io/file-stream.cpp" \
    "$runtime/system/io/binary-reader.cpp" \
    "$runtime/system/io/binary-writer.cpp" \
    "$dependencies/EASTL/source/allocator_eastl.cpp" \
    "$dependencies/EASTL/source/hashtable.cpp" -o "$output/custom-streams"
"$output/custom-streams"

# Each storage flag is independent: exercise the six mixed selections too.
for selection in 001 010 011 100 101 110; do
    std_string=$(printf '%s' "$selection" | cut -c1)
    std_vector=$(printf '%s' "$selection" | cut -c2)
    std_map=$(printf '%s' "$selection" | cut -c3)
    "$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST \
        -DEA_COMPILER_HAS_INTTYPES \
        -DHE_CPP_USE_STD_STRING="$std_string" -DHE_CPP_USE_STD_VECTOR="$std_vector" \
        -DHE_CPP_USE_STD_UNORDERED_MAP="$std_map" \
        -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture/custom" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        "$fixture/smoke.cpp" "$dependencies/EASTL/source/allocator_eastl.cpp" \
        "$dependencies/EASTL/source/hashtable.cpp" -o "$output/mixed-$selection"
    "$output/mixed-$selection"
done

if [ -n "${TARGET_CXX:-}" ]; then
    "$TARGET_CXX" -std=c++20 -ffreestanding -fno-exceptions -fno-rtti \
        -DHE_CPP_USE_STD_CHRONO=0 -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture/custom" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        -c "$fixture/guid_smoke.cpp" -o "$output/guid-target.o"
    "$TARGET_CXX" -std=c++20 -ffreestanding -fno-exceptions -fno-rtti \
        -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture/custom" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        -c "$fixture/smoke.cpp" -o "$output/target.o"
    "$TARGET_CXX" -std=c++20 -ffreestanding -fno-exceptions -fno-rtti \
        -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture/custom" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        -c "$fixture/shared_ptr_smoke.cpp" -o "$output/shared-ptr-target.o"
    "$TARGET_CXX" -std=c++20 -ffreestanding -fno-exceptions -fno-rtti \
        -DHE_CPP_USE_STD_CHRONO=0 \
        -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture/custom" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        -c "$fixture/services.cpp" -o "$output/services-target.o"
    "$TARGET_CXX" -std=c++20 -ffreestanding -fno-exceptions -fno-rtti \
        -DHE_CPP_USE_HOSTED_FILE_SYSTEM=0 \
        -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture/custom" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        -c "$fixture/streams.cpp" -o "$output/streams-target.o"
    for stream_source in memory-stream file-stream binary-reader binary-writer; do
        "$TARGET_CXX" -std=c++20 -ffreestanding -fno-exceptions -fno-rtti \
            -DHE_CPP_USE_HOSTED_FILE_SYSTEM=0 \
            -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
            -I"$fixture/custom" -I"$fixture" -I"$runtime" \
            -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
            -c "$runtime/system/io/$stream_source.cpp" -o "$output/$stream_source-target.o"
    done
    "$TARGET_CXX" -std=c++20 -ffreestanding -fno-exceptions -fno-rtti \
        -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture/custom" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        -c "$fixture/number_parse_smoke.cpp" -o "$output/number-parse-target.o"
    "$TARGET_CXX" -std=c++20 -ffreestanding -fno-exceptions -fno-rtti \
        -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture/custom" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        -c "$fixture/debug_fail.cpp" -o "$output/debug-fail-target.o"
fi
if [ -n "${GENERATED_OUTPUT:-}" ]; then
    "$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST \
        -DEA_COMPILER_HAS_INTTYPES -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture" -I"$GENERATED_OUTPUT" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        "$fixture/generated-smoke.cpp" "$GENERATED_OUTPUT/StringGate.cpp" \
        "$dependencies/EASTL/source/allocator_eastl.cpp" \
        "$dependencies/EASTL/source/hashtable.cpp" -o "$output/generated"
    "$output/generated"
    for failure in fail null; do
        result=0
        "$output/generated" "$failure" || result=$?
        test "$result" -eq 73
    done
    if [ -n "${TARGET_CXX:-}" ]; then
        "$TARGET_CXX" -std=c++20 -ffreestanding -fno-exceptions -fno-rtti \
            -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
            -I"$fixture" -I"$GENERATED_OUTPUT" \
            -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
            -c "$GENERATED_OUTPUT/StringGate.cpp" -o "$output/generated-target.o"
    fi
fi
for math_mode in hosted custom; do
    "$cxx" -std=c++20 -DHE_CPP_TEST_HOST -DEA_COMPILER_HAS_INTTYPES \
        -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
        -I"$fixture/$math_mode" -I"$fixture" -I"$runtime" \
        -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
        "$fixture/math_extensions.cpp" "$dependencies/EASTL/source/allocator_eastl.cpp" \
        -o "$output/math-extensions-$math_mode"
    "$output/math-extensions-$math_mode"
    result=0
    "$output/math-extensions-$math_mode" nan || result=$?
    test "$result" -eq 73
done
"$cxx" -std=c++20 -fno-exceptions -fno-rtti -Wall -Wextra -Werror -DHE_CPP_TEST_HOST \
    -I"$fixture/hosted" -I"$runtime" \
    "$fixture/algorithm_smoke.cpp" -o "$output/algorithm-smoke"
"$output/algorithm-smoke"

"$cxx" -std=c++20 -DHE_CPP_TEST_HOST -I"$fixture/hosted" -I"$runtime" \
    "$fixture/managed-unicode.cpp" -o "$output/managed-unicode"
"$cxx" -std=c++20 -O2 -DHE_CPP_TEST_HOST -I"$fixture/hosted" -I"$runtime" \
    "$fixture/string-builder-growth.cpp" -o "$output/string-builder-growth"
"$output/string-builder-growth"
"$output/managed-unicode"

freestanding_flags="-std=c++20 -fno-exceptions -fno-rtti -Wall -Wextra -Werror -DHE_CPP_TEST_HOST"
freestanding_includes="-I$fixture/poison -I$fixture/freestanding -I$fixture -I$runtime"

"$cxx" $freestanding_flags -I"$fixture/freestanding" -I"$fixture" -I"$runtime" \
    "$fixture/managed-unicode.cpp" "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" \
    -o "$output/managed-unicode-freestanding"
"$cxx" $freestanding_flags -O2 -I"$fixture/freestanding" -I"$fixture" -I"$runtime" \
    "$fixture/string-builder-growth.cpp" "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" \
    -o "$output/string-builder-growth-freestanding"
"$output/string-builder-growth-freestanding"
"$output/managed-unicode-freestanding"

# Numeric formatting retains hosted output without hosted stdio/locale dependencies.
"$cxx" -std=c++20 -Wall -Wextra -Werror -DHE_CPP_NUMERIC_FORMAT_PARITY \
    -I"$fixture/hosted" -I"$runtime" "$fixture/numeric_format_smoke.cpp" -o "$output/numeric-format-hosted"
"$output/numeric-format-hosted"
"$cxx" -std=c++20 -fno-exceptions -fno-rtti -DHE_CPP_TEST_HOST -DHE_CPP_NUMERIC_FORMAT_PARITY \
    -DEA_COMPILER_HAS_INTTYPES -DEASTL_EXCEPTIONS_ENABLED=0 -DEASTL_ASSERT_ENABLED=0 \
    -I"$fixture/numeric-format-poison" -I"$fixture/custom" -I"$fixture" -I"$runtime" \
    -I"$dependencies/EASTL/include" -I"$dependencies/EABase/include/Common" \
    "$fixture/numeric_format_smoke.cpp" "$dependencies/EASTL/source/allocator_eastl.cpp" \
    "$dependencies/EASTL/source/hashtable.cpp" -o "$output/numeric-format-custom"
"$output/numeric-format-custom"

if "$cxx" $freestanding_flags $freestanding_includes \
    -c "$fixture/hosted_services_guard.cpp" -o "$output/hosted-services-guard.o" \
    >"$output/hosted-services-guard.log" 2>&1; then
    echo 'Hosted threading service unexpectedly compiled under the freestanding runtime.' >&2
    exit 1
fi
grep -q 'hosted threading or OS facilities' "$output/hosted-services-guard.log"

"$cxx" $freestanding_flags $freestanding_includes \
    "$fixture/algorithm_smoke.cpp" -o "$output/freestanding-algorithm-smoke"
"$output/freestanding-algorithm-smoke"

"$cxx" $freestanding_flags $freestanding_includes \
    "$fixture/freestanding_provider_smoke.cpp" \
    "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" \
    -o "$output/freestanding-provider-smoke"
"$output/freestanding-provider-smoke"
result=0
"$output/freestanding-provider-smoke" fail || result=$?
test "$result" -eq 73

"$cxx" $freestanding_flags $freestanding_includes \
    "$fixture/smoke.cpp" "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" \
    -o "$output/freestanding-smoke"
"$output/freestanding-smoke"
result=0
"$output/freestanding-smoke" fail >"$output/freestanding-fatal.stdout" 2>"$output/freestanding-fatal.stderr" || result=$?
test "$result" -eq 73
# freestanding/helcpp_config.hpp sets HE_CPP_COMPACT_NATIVE_EXCEPTION_MESSAGES=1: every exception's
# what() collapses to the fixed literal "Exception" regardless of subtype or caller message, so the
# custom message this fixture raises never reaches stderr here (see native_exceptions.hpp's compact
# Exception constructors). Check for that canonical text instead of the caller's own message, and that
# something was actually written (an empty file would also fail to match "expected runtime failure",
# which this replaces, so require non-empty output too).
test -s "$output/freestanding-fatal.stderr"
grep -qx 'Exception' "$output/freestanding-fatal.stderr"

"$cxx" $freestanding_flags $freestanding_includes \
    "$fixture/services.cpp" "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" \
    -o "$output/freestanding-services"
"$output/freestanding-services"

"$cxx" $freestanding_flags $freestanding_includes \
    "$fixture/streams.cpp" "$fixture/streams-main.cpp" \
    "$runtime/system/io/memory-stream.cpp" \
    "$runtime/system/io/file-stream.cpp" \
    "$runtime/system/io/binary-reader.cpp" \
    "$runtime/system/io/binary-writer.cpp" \
    "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" \
    -o "$output/freestanding-streams"
"$output/freestanding-streams"

"$cxx" $freestanding_flags $freestanding_includes \
    "$fixture/number_parse_smoke.cpp" "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" \
    -o "$output/freestanding-number-parse"
"$output/freestanding-number-parse"

"$cxx" $freestanding_flags $freestanding_includes \
    "$fixture/debug_fail.cpp" "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" \
    -o "$output/freestanding-debug-fail"
result=0
"$output/freestanding-debug-fail" >"$output/freestanding-debug-fail.stdout" 2>"$output/freestanding-debug-fail.stderr" || result=$?
test "$result" -eq 73
# Same compact-message collapse as the freestanding-smoke check above: System::Diagnostics::Debug::Fail
# discards its message under HE_CPP_COMPACT_NATIVE_EXCEPTION_MESSAGES=1 (see debug.hpp) and raises a
# default-constructed InvalidOperationException, whose what() is also the canonical "Exception" literal.
test -s "$output/freestanding-debug-fail.stderr"
grep -qx 'Exception' "$output/freestanding-debug-fail.stderr"

# HE_CPP_FREESTANDING_MATH_SOFTWARE has to reach both translation units, not just the fixture that
# defines it at the top of its own source: freestanding_math.cpp is compiled separately and would
# otherwise see this host's usable <math.h>, select the hosted path and define nothing to link with.
"$cxx" -std=c++20 -fno-exceptions -fno-rtti -Wall -Wextra -Werror -DHE_CPP_TEST_HOST \
    -DHE_CPP_FREESTANDING_MATH_SOFTWARE=1 \
    -I"$runtime" "$fixture/freestanding_math_smoke.cpp" "$runtime/runtime/freestanding/freestanding_math.cpp" \
    -o "$output/freestanding-math-smoke" -lm
"$output/freestanding-math-smoke"

if [ -n "${TARGET_CXX:-}" ]; then
    target_freestanding_flags="-std=c++20 -fno-exceptions -fno-rtti -Os"
    for source in smoke services streams number_parse_smoke debug_fail freestanding_provider_smoke algorithm_smoke; do
        "$TARGET_CXX" $target_freestanding_flags $freestanding_includes \
            -c "$fixture/$source.cpp" -o "$output/$source-freestanding-target.o"
    done
    for source in memory-stream file-stream binary-reader binary-writer; do
        "$TARGET_CXX" $target_freestanding_flags $freestanding_includes \
            -c "$runtime/system/io/$source.cpp" -o "$output/$source-freestanding-target.o"
    done
    "$TARGET_CXX" $target_freestanding_flags $freestanding_includes \
        -c "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" -o "$output/hooks-default-freestanding-target.o"
    "$TARGET_CXX" $target_freestanding_flags -I"$runtime" \
        -c "$runtime/runtime/freestanding/freestanding_math.cpp" -o "$output/freestanding-math-target.o"
    "$TARGET_CXX" $target_freestanding_flags $freestanding_includes \
        -c "$fixture/math_extensions.cpp" -o "$output/math-extensions-freestanding-target.o"
fi

if [ -n "${GENERATED_FREESTANDING_OUTPUT:-}" ]; then
    # -Wall -Wextra -Werror, the same as $freestanding_flags above: the generated StringGate.cpp and
    # every runtime header it drags in must build warning-free under the freestanding runtime, so a
    # new warning in either fails the run instead of being buried in the log. freestanding_math.cpp is
    # linked here even though this fixture never reaches system/math.hpp: the generated
    # helcpp_config.hpp sets HE_CPP_RUNTIME_FREESTANDING, so freestanding_math.hpp now takes the
    # software path on this host too and the file defines the C math names itself rather than
    # deferring to a platform libm it would never have on the target. Any generated freestanding tree
    # that does reach system/math.hpp needs it on the link line for exactly that reason.
    "$cxx" -std=c++20 -fno-exceptions -fno-rtti -Wall -Wextra -Werror -DHE_CPP_TEST_HOST \
        -I"$fixture/poison" -I"$fixture" -I"$GENERATED_FREESTANDING_OUTPUT" -I"$runtime" \
        "$fixture/generated-smoke.cpp" "$GENERATED_FREESTANDING_OUTPUT/StringGate.cpp" \
        "$runtime/runtime/freestanding/freestanding_hooks_default.cpp" \
        "$runtime/runtime/freestanding/freestanding_math.cpp" \
        -o "$output/generated-freestanding"
    "$output/generated-freestanding"
    for failure in fail null; do
        result=0
        "$output/generated-freestanding" "$failure" || result=$?
        test "$result" -eq 73
    done
    if [ -n "${TARGET_CXX:-}" ]; then
        "$TARGET_CXX" $target_freestanding_flags -I"$fixture/poison" -I"$fixture" -I"$GENERATED_FREESTANDING_OUTPUT" -I"$runtime" \
            -c "$GENERATED_FREESTANDING_OUTPUT/StringGate.cpp" -o "$output/generated-freestanding-target.o"
    fi
fi

echo 'Runtime capability fixtures passed.'


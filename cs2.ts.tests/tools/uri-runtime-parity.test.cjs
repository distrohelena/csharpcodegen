const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const canonicalRoot = path.resolve(__dirname, '../../cs2.ts/.net.ts');
const root = process.env.CS2_URI_RUNTIME_ROOT || canonicalRoot;
const ts = require(path.join(canonicalRoot, 'node_modules/typescript'));
// The extractor emits same-stem .json metadata; resolve source modules before those sidecars, as the TS bundler does.
const jsonLoader = require.extensions['.json'];
delete require.extensions['.json'];
require.extensions['.ts'] = (module, file) => module._compile(ts.transpileModule(fs.readFileSync(file, 'utf8'), { compilerOptions: { target: ts.ScriptTarget.ES2020, module: ts.ModuleKind.CommonJS } }).outputText, file);
require.extensions['.json'] = jsonLoader;
const { Uri } = require(path.join(root, 'system/uri.ts'));
const { ArgumentNullException } = require(path.join(root, 'system/argument-null.exception.ts'));

test('URI unescaping preserves malformed bytes, raw plus and single-pass percent decoding', () => {
    assert.equal(Uri.UnescapeDataString('%E2%82%41'), '%E2%82A');
    assert.equal(Uri.UnescapeDataString('%ED%A0%80'), '%ED%A0%80');
    assert.equal(Uri.UnescapeDataString('%FF%C2%A3'), '%FF' + String.fromCharCode(0xa3));
    assert.equal(Uri.UnescapeDataString('%EF%BB%BF'), String.fromCharCode(0xfeff));
    assert.equal(Uri.UnescapeDataString('%F0%9F%92%A9'), String.fromCodePoint(0x1f4a9));
    assert.equal(Uri.UnescapeDataString('%2B+%2525'), '++%25');
    assert.throws(() => Uri.UnescapeDataString(null), ArgumentNullException);
});

test('URI unescaping matches the CLR oracle for every supplied UTF-16 fixture', { skip: !process.env.CS2_URI_PARITY_FIXTURE }, () => {
    const rows = JSON.parse(fs.readFileSync(process.env.CS2_URI_PARITY_FIXTURE, 'utf8'));
    for (const row of rows) {
        const input = row.Units === null ? null : row.Units.map(unit => String.fromCharCode(unit)).join('');
        if (row.Exception !== null) {
            assert.throws(() => Uri.UnescapeDataString(input), error => error instanceof ArgumentNullException && error.ParamName === row.Parameter, row.Name);
        } else {
            const actual = Uri.UnescapeDataString(input);
            const units = Array.from({ length: actual.length }, (_, index) => actual.charCodeAt(index));
            assert.deepEqual(units, row.ExpectedUnits, row.Name);
        }
    }
    console.log(`CLR URI oracle cases: ${rows.length}`);
});

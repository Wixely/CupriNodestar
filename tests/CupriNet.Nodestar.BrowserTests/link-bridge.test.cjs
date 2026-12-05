const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const test = require('node:test');

test('long links survive size queries and are consumed only after copying', () => {
  const library = {};
  let copied;
  const link = 'cuprinet://intone/' + 'a'.repeat(16000);
  const context = {
    LibraryManager: { library },
    mergeInto: Object.assign,
    lengthBytesUTF8: value => Buffer.byteLength(value, 'utf8'),
    stringToUTF8: value => { copied = value; },
    __cupri: { seed: link, pending: link },
  };
  vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../../clients/web/wwwroot/imports.js'), 'utf8'), context);

  assert.equal(library.cupri_seed(0, 0), link.length);
  assert.equal(library.cupri_seed(1, 4096), -1);
  assert.equal(library.cupri_seed(1, link.length + 1), link.length);
  assert.equal(copied, link);

  assert.equal(library.cupri_take_link(0, 0), link.length);
  assert.equal(context.__cupri.pending, link);
  assert.equal(library.cupri_take_link(1, 8192), -1);
  assert.equal(context.__cupri.pending, link);
  assert.equal(library.cupri_take_link(1, link.length + 1), link.length);
  assert.equal(copied, link);
  assert.equal(library.cupri_take_link(0, 0), 0);
});

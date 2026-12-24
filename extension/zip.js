// Small ZIP writer for the already-compressed PNG files. No external scripts.
(() => {
  const table = Array.from({ length: 256 }, (_, n) => {
    for (let k = 0; k < 8; k++) n = n & 1 ? 0xedb88320 ^ (n >>> 1) : n >>> 1;
    return n >>> 0;
  });
  async function checksum(blob) {
    let crc = -1;
    const chunk = 1024 * 1024;
    for (let offset = 0; offset < blob.size; offset += chunk) {
      const data = new Uint8Array(await blob.slice(offset, offset + chunk).arrayBuffer());
      for (const x of data) crc = table[(crc ^ x) & 255] ^ (crc >>> 8);
    }
    return (crc ^ -1) >>> 0;
  }
  globalThis.omniZip = async (entries) => {
    const local = [],
      index = [];
    let offset = 0,
      total = 0;
    for (const { name, blob } of entries) {
      const label = new TextEncoder().encode(name);
      const sum = await checksum(blob);
      for (const central of [false, true]) {
        const h = new Uint8Array(central ? 46 : 30),
          view = new DataView(h.buffer);
        const u16 = (i, v) => view.setUint16(i, v, true),
          u32 = (i, v) => view.setUint32(i, v, true);
        u32(0, central ? 0x02014b50 : 0x04034b50);
        const d = central ? 6 : 4;
        if (central) {
          u16(4, 20);
          u32(42, offset);
        }
        u16(d, 20);
        u16(d + 2, 0x800);
        u16(d + 8, 33);
        u32(d + 10, sum);
        u32(d + 14, blob.size);
        u32(d + 18, blob.size);
        u16(d + 22, label.length);
        if (central) {
          index.push(h, label);
          total += h.length + label.length;
        } else {
          // Keep the original immutable Blob. The temporary checksum buffer can be
          // reclaimed immediately, even for archives containing many large images.
          local.push(h, label, blob);
        }
      }
      offset += 30 + label.length + blob.size;
    }
    const end = new DataView(new ArrayBuffer(22));
    end.setUint32(0, 0x06054b50, true);
    end.setUint16(8, entries.length, true);
    end.setUint16(10, entries.length, true);
    end.setUint32(12, total, true);
    end.setUint32(16, offset, true);
    return new Blob([...local, ...index, end], { type: 'application/zip' });
  };
  // OOXML workbook: inline strings keep data literal even if a cell starts with '='.
  globalThis.omniWorkbook = async (rows, header = true) => {
    const type = 'application/vnd.openxmlformats-officedocument.spreadsheetml.';
    const rel = 'http://schemas.openxmlformats.org/officeDocument/2006/relationships';
    const pkg = 'http://schemas.openxmlformats.org/package/2006/relationships';
    const xml = 'http://schemas.openxmlformats.org/spreadsheetml/2006/main';
    const escape = (value) =>
      String(value)
        .replace(/[\u0000-\u0008\u000b\u000c\u000e-\u001f\ufffe\uffff]/g, '')
        .replace(
          /[&<>"']/g,
          (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&apos;' })[c]
        );
    const col = (index) => {
      let name = '';
      for (let i = index + 1; i > 0; i = Math.floor((i - 1) / 26))
        name = String.fromCharCode(65 + ((i - 1) % 26)) + name;
      return name;
    };
    const files = [];
    const include = (name, body) =>
      files.push({ name, blob: new Blob(['<?xml version="1.0" encoding="UTF-8" standalone="yes"?>', body]) });
    include(
      '[Content_Types].xml',
      '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">' +
        '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>' +
        '<Default Extension="xml" ContentType="application/xml"/>' +
        '<Override PartName="/xl/workbook.xml" ContentType="' +
        type +
        'sheet.main+xml"/>' +
        '<Override PartName="/xl/styles.xml" ContentType="' +
        type +
        'styles+xml"/>' +
        '<Override PartName="/xl/worksheets/sheet1.xml" ContentType="' +
        type +
        'worksheet+xml"/></Types>'
    );
    const relation = (id, kind, target, extra = '') =>
      '<Relationship Id="rId' +
      id +
      '" Type="' +
      rel +
      '/' +
      kind +
      '" Target="' +
      escape(target) +
      '" ' +
      extra +
      '/>';
    const links = (body) => '<Relationships xmlns="' + pkg + '">' + body + '</Relationships>';
    include('_rels/.rels', links(relation(1, 'officeDocument', 'xl/workbook.xml')));
    include(
      'xl/workbook.xml',
      '<workbook xmlns="' +
        xml +
        '" xmlns:r="' +
        rel +
        '"><sheets><sheet name="OmniCopy" sheetId="1" r:id="rId1"/></sheets></workbook>'
    );
    include(
      'xl/_rels/workbook.xml.rels',
      links(relation(1, 'worksheet', 'worksheets/sheet1.xml') + relation(2, 'styles', 'styles.xml'))
    );
    include(
      'xl/styles.xml',
      '<styleSheet xmlns="' +
        xml +
        '">' +
        '<fonts count="3"><font><sz val="11"/><color rgb="FF17203B"/><name val="Calibri"/></font>' +
        '<font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>' +
        '<font><u/><sz val="11"/><color rgb="FF2145DC"/><name val="Calibri"/></font></fonts>' +
        '<fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>' +
        '<fill><patternFill patternType="solid"><fgColor rgb="FF2449EC"/><bgColor indexed="64"/></patternFill></fill></fills>' +
        '<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>' +
        '<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>' +
        '<cellXfs count="3"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>' +
        '<xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/>' +
        '<xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/></cellXfs>' +
        '<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>'
    );
    const widths = [],
      urlRefs = [],
      urlMap = [];
    // Escape rows in batches to avoid holding both a large UTF-16 XML string
    // and its encoded copy for the entire workbook.
    const records = [];
    let batch = [],
      size = 0;
    rows.forEach((row, index) => {
      const cells = row
        .map((raw, i) => {
          const v = String(raw),
            ref = col(i) + (index + 1);
          widths[i] = Math.max(widths[i] || 13, Math.min(54, 4 + v.replace(/[^\x00-\xff]/g, 'aa').length));
          const title = header && index === 0;
          if (!title && /^-?(0|[1-9]\d*)(\.\d+)?$/.test(v) && v.replace(/\D/g, '').length <= 15) {
            return '<c r="' + ref + '"><v>' + v + '</v></c>';
          }
          let style = title ? 1 : 0;
          if (!title && /^https?:\/\/[^\s<>"]+$/i.test(v) && v.length < 2048) {
            const id = urlRefs.length + 1;
            urlRefs.push('<hyperlink ref="' + ref + '" r:id="rId' + id + '"/>');
            urlMap.push(relation(id, 'hyperlink', v, 'TargetMode="External"'));
            style = 2;
          }
          const content = escape(v).replace(/_x([a-f\d]{4})_/gi, '_x005F_x$1_');
          return (
            '<c r="' +
            ref +
            '" s="' +
            style +
            '" t="inlineStr"><is><t xml:space="preserve">' +
            content +
            '</t></is></c>'
          );
        })
        .join('');
      batch.push('<row r="' + (index + 1) + '" ht="22" customHeight="1">' + cells + '</row>');
      size += cells.length;
      if (size >= 524288 || index === rows.length - 1) {
        records.push(new Blob(batch));
        batch = [];
        size = 0;
      }
    });
    const pane = header ? '<pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/>' : '';
    const columns = widths
      .map((w, i) => '<col min="' + (i + 1) + '" max="' + (i + 1) + '" width="' + w + '" customWidth="1"/>')
      .join('');
    if (urlMap.length) include('xl/worksheets/_rels/sheet1.xml.rels', links(urlMap.join('')));
    include(
      'xl/worksheets/sheet1.xml',
      new Blob([
        '<worksheet xmlns="' +
          xml +
          '" xmlns:r="' +
          rel +
          '">' +
          '<sheetViews><sheetView workbookViewId="0">' +
          pane +
          '</sheetView></sheetViews><cols>' +
          columns +
          '</cols>' +
          '<sheetData>',
        ...records,
        '</sheetData>' +
          (header && rows.length > 1
            ? '<autoFilter ref="A1:' + col(widths.length - 1) + rows.length + '"/>'
            : '') +
          (urlRefs.length ? '<hyperlinks>' + urlRefs.join('') + '</hyperlinks>' : '') +
          '</worksheet>',
      ])
    );
    return new Blob([await globalThis.omniZip(files)], { type: type + 'sheet' });
  };
})();

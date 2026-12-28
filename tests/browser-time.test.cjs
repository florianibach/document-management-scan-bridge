const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const source = fs.readFileSync(path.join(__dirname, '../src/PaperlessScanBridge.Web/wwwroot/browserTime.js'), 'utf8');
const modulePromise = import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

test('same instant follows two browser time zones and locales', async () => {
    const { format } = await modulePromise;
    const instant = '2026-12-27T00:11:00Z';
    assert.equal(format(instant, 'datetime', { locale: 'en-US', timeZone: 'America/New_York' }), '12/26/26, 7:11 PM');
    assert.equal(format(instant, 'datetime', { locale: 'en-GB', timeZone: 'Europe/Berlin' }), '27/12/2026, 01:11');
});

test('non-whole-hour offsets, day rollover and locale hour cycles are handled by Intl', async () => {
    const { format } = await modulePromise;
    const instant = '2026-12-27T23:30:00Z';
    assert.equal(format(instant, 'datetime', { locale: 'en-US', timeZone: 'Asia/Kolkata' }), '12/28/26, 5:00 AM');
    assert.equal(format('2026-12-27T00:11:00Z', 'datetime', { locale: 'en-US', timeZone: 'Asia/Kolkata' }), '12/27/26, 5:41 AM');
    assert.equal(format(instant, 'datetime', { locale: 'en-US', timeZone: 'Pacific/Auckland' }), '12/28/26, 12:30 PM');
    assert.equal(format(instant, 'datetime', { locale: 'en-US', timeZone: 'America/Los_Angeles' }), '12/27/26, 3:30 PM');
});

test('daylight-saving boundary changes the offset without server help', async () => {
    const { format } = await modulePromise;
    assert.equal(format('2026-03-08T06:59:00Z', 'datetime', { locale: 'en-US', timeZone: 'America/New_York' }), '3/8/26, 1:59 AM');
    assert.equal(format('2026-03-08T07:01:00Z', 'datetime', { locale: 'en-US', timeZone: 'America/New_York' }), '3/8/26, 3:01 AM');
});

test('historical non-current offsets are taken from the IANA database', async () => {
    const { format } = await modulePromise;
    assert.equal(format('1985-01-01T00:00:00Z', 'datetime', { locale: 'en-US', timeZone: 'Asia/Kathmandu' }), '1/1/85, 5:30 AM');
    assert.equal(format('2026-01-01T00:00:00Z', 'datetime', { locale: 'en-US', timeZone: 'Asia/Kathmandu' }), '1/1/26, 5:45 AM');
});

test('date-only values keep their calendar date in every time zone', async () => {
    const { format } = await modulePromise;
    for (const timeZone of ['Pacific/Kiritimati', 'America/Los_Angeles', 'Asia/Kolkata']) {
        assert.equal(format('2026-12-27', 'date', { locale: 'en-US', timeZone }), 'Dec 27, 2026');
    }
    assert.equal(format('2027-01-01', 'date', { locale: 'en-GB', timeZone: 'America/Los_Angeles' }), '1 Jan 2027');
});

test('invalid values produce an empty result so the UTC fallback stays visible', async () => {
    const { format } = await modulePromise;
    assert.equal(format('not-a-date', 'datetime', {}), '');
    assert.equal(format('2026-02-30', 'date', {}), '');
    assert.equal(format('', 'datetime', {}), '');
});

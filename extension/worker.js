importScripts('shelf.js');
// One short-lived connection per browser. Only top-frame extension requests are served.
const HOST = 'io.github.foamfish01.omnicopy';
let port,
  serial = 0;
const calls = new Map();
function sendNative(packet) {
  if (!port) {
    const peer = chrome.runtime.connectNative(HOST);
    port = peer;
    peer.onMessage.addListener((msg) => {
      const job = calls.get(msg.id);
      if (job) {
        clearTimeout(job.timer);
        calls.delete(msg.id);
        job.resolve(msg);
      }
    });
    peer.onDisconnect.addListener(() => {
      void chrome.runtime.lastError;
      if (port !== peer) return;
      port = null;
      for (const job of calls.values()) {
        clearTimeout(job.timer);
        job.resolve({ ok: false, missing: true });
      }
      calls.clear();
    });
  }
  const id = ++serial;
  return new Promise((resolve) => {
    const timer = setTimeout(() => {
      calls.delete(id);
      resolve({ ok: false, error: '助手响应超时，请重试。' });
    }, 12000);
    calls.set(id, { resolve, timer });
    port.postMessage({ ...packet, id });
  });
}
const validTab = async (sender) => {
  const [tab] = await chrome.tabs.query({ active: true, windowId: sender.tab.windowId });
  return tab?.id === sender.tab.id;
};
async function openCollection() {
  const url = chrome.runtime.getURL('collection.html');
  const [open] = (await chrome.runtime.getContexts?.({ contextTypes: ['TAB'], documentUrls: [url] })) || [];
  if (open) {
    try {
      await chrome.tabs.update(open.tabId, { active: true });
      await chrome.windows.update(open.windowId, { focused: true });
      return;
    } catch {
      // The collection tab can be closed between querying and switching to it.
    }
  }
  await chrome.tabs.create({ url });
}
chrome.commands.onCommand.addListener((command, tab) => {
  if (command === 'collection' && tab && !tab.incognito) openCollection().catch(() => {});
});
async function respond(m, sender) {
  if (sender.id !== chrome.runtime.id || sender.frameId !== 0 || !sender.tab || !(await validTab(sender)))
    throw Error('请回到原来的网页重新框选。');
  if (m.action === 'collect' || m.action === 'openCollection') {
    if (sender.tab.incognito || chrome.extension.inIncognitoContext)
      throw Error('隐身窗口不能使用收集夹。仍可使用复制和下载。');
    if (m.action === 'openCollection') await openCollection();
    else {
      const page = new URL(sender.url);
      if (!/^https?:$/.test(page.protocol)) throw Error('收集夹仅支持普通网页。');
      await OmniShelf.add(m.entry, page.hostname);
    }
    return { ok: true };
  }
  if (m.action === 'capture') {
    const data = await chrome.tabs.captureVisibleTab(sender.tab.windowId, { format: 'png' });
    if (!(await validTab(sender))) throw Error('切换了标签页，请重新框选。');
    return { data };
  }
  if (m.action === 'retry') {
    await chrome.scripting.executeScript({ target: { tabId: sender.tab.id }, files: ['capture.js'] });
    return { ok: true };
  }
  if (m.action === 'ocr') {
    try {
      return await chrome.runtime.sendNativeMessage(HOST, { id: 1, ocr: m.lang, shot: m.shot });
    } catch {
      return { ok: false, error: '无法连接 Windows 助手，请安装或更新后再试。' };
    }
  }
  if (m.action === 'smart') return sendNative(m.packet);
  if (m.action === 'help') {
    await chrome.runtime.openOptionsPage();
    return { ok: true };
  }
  throw Error('未知操作');
}
chrome.runtime.onMessage.addListener((m, s, reply) => {
  respond(m, s)
    .then(reply)
    .catch((e) => reply({ error: String(e.message) }));
  return true;
});
chrome.action.onClicked.addListener(async (tab) => {
  try {
    await chrome.action.setBadgeText({ tabId: tab.id, text: '' });
    await chrome.scripting.executeScript({
      target: { tabId: tab.id },
      files: ['engine.js', 'zip.js', 'scroll.js', 'capture.js'],
    });
  } catch {
    await chrome.action.setBadgeBackgroundColor({ tabId: tab.id, color: '#bd472d' });
    await chrome.action.setBadgeText({ tabId: tab.id, text: '!' });
    await chrome.runtime.openOptionsPage();
  }
});

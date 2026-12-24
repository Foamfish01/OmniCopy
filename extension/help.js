const control = document.querySelector('#test');
const statusEl = document.querySelector('#status');
document.querySelector('#identity').textContent = chrome.runtime.id;
chrome.commands.getAll().then((commands) => {
  const key = commands.find((c) => c.name === '_execute_action')?.shortcut;
  document.querySelector('#shortcut').textContent = key || '（请在扩展管理页设置快捷键）';
  document.querySelector('#collection-key').textContent =
    commands.find((c) => c.name === 'collection')?.shortcut || '（请设置收集夹快捷键）';
});
control.addEventListener('click', async () => {
  control.disabled = true;
  statusEl.textContent = '正在连接…';
  try {
    const reply = await chrome.runtime.sendNativeMessage('io.github.foamfish01.omnicopy', {
      ping: true,
      id: 1,
    });
    statusEl.textContent = reply.ok ? '连接正常，已就绪。' : '助手版本不匹配，请更新。';
  } catch {
    statusEl.textContent = '未连接，仍可使用手动复制和导出。';
  } finally {
    control.disabled = false;
  }
});

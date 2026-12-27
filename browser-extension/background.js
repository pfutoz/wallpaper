// MultiMonitor Wallpaper ローカル連携 API のベース URL（ローカルホスト限定）
const API_BASE = "http://127.0.0.1:48765/api";
const ROOT_MENU_ID = "mmw_root";
const REFRESH_MENU_ID = "mmw_refresh";
const REVERT_MENU_ID = "mmw_revert";

let cachedMonitors = [];

// デスクトップアプリから現在アクティブなモニタ一覧を取得する
async function fetchMonitors() {
  try {
    const res = await fetch(`${API_BASE}/monitors`, { cache: "no-store" });
    if (!res.ok) return [];
    const data = await res.json();
    return Array.isArray(data.monitors) ? data.monitors : [];
  } catch {
    return [];
  }
}

// 接続中モニタ一覧に合わせて画像の右クリックコンテキストメニューを動的に再構築する
async function rebuildContextMenus() {
  cachedMonitors = await fetchMonitors();

  await chrome.contextMenus.removeAll();

  chrome.contextMenus.create({
    id: ROOT_MENU_ID,
    title: "マルチモニタ壁紙に設定",
    contexts: ["image"]
  });

  if (cachedMonitors.length === 0) {
    chrome.contextMenus.create({
      id: "mmw_offline",
      parentId: ROOT_MENU_ID,
      title: "アプリ未起動（MultiMonitor Wallpaper を起動してください）",
      contexts: ["image"],
      enabled: false
    });
  } else {
    for (const m of cachedMonitors) {
      const primaryTag = m.isPrimary ? " [主]" : "";
      chrome.contextMenus.create({
        id: `set::${m.devicePath}`,
        parentId: ROOT_MENU_ID,
        title: `${m.displayLabel}${primaryTag} (${m.width}x${m.height}) に設定`,
        contexts: ["image"]
      });
    }

    if (cachedMonitors.length > 1) {
      chrome.contextMenus.create({
        id: "mmw_sep_1",
        parentId: ROOT_MENU_ID,
        type: "separator",
        contexts: ["image"]
      });

      for (const m of cachedMonitors) {
        chrome.contextMenus.create({
          id: `set_only::${m.devicePath}`,
          parentId: ROOT_MENU_ID,
          title: `${m.displayLabel} のみ設定（他は単色黒）`,
          contexts: ["image"]
        });
      }
    }

    chrome.contextMenus.create({
      id: "mmw_sep_2",
      parentId: ROOT_MENU_ID,
      type: "separator",
      contexts: ["image"]
    });

    chrome.contextMenus.create({
      id: REVERT_MENU_ID,
      parentId: ROOT_MENU_ID,
      title: "直前の壁紙に戻す",
      contexts: ["image"]
    });
  }

  chrome.contextMenus.create({
    id: REFRESH_MENU_ID,
    parentId: ROOT_MENU_ID,
    title: "モニタ一覧を再読み込み",
    contexts: ["image"]
  });
}

// ブラウザの Cookie/セッションを引き継いで画像を取得し Base64 文字列へ変換する
async function fetchImageAsBase64(url) {
  const response = await fetch(url, { credentials: "include" });
  if (!response.ok) {
    throw new Error(`HTTP ${response.status}`);
  }
  const blob = await response.blob();
  const arrayBuffer = await blob.arrayBuffer();
  const bytes = new Uint8Array(arrayBuffer);
  let binary = "";
  const chunkSize = 0x8000;
  for (let i = 0; i < bytes.length; i += chunkSize) {
    binary += String.fromCharCode(...bytes.subarray(i, i + chunkSize));
  }
  return btoa(binary);
}

function showNotification(title, message) {
  chrome.notifications.create({
    type: "basic",
    iconUrl: "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==",
    title,
    message
  });
}

chrome.contextMenus.onClicked.addListener(async (info) => {
  const menuId = String(info.menuItemId);

  if (menuId === REFRESH_MENU_ID) {
    await rebuildContextMenus();
    showNotification("MultiMonitor Wallpaper", `モニタ一覧を更新しました（${cachedMonitors.length} 台検出）。`);
    return;
  }

  if (menuId === REVERT_MENU_ID) {
    try {
      const res = await fetch(`${API_BASE}/revert`, { method: "POST" });
      const data = await res.json();
      showNotification("MultiMonitor Wallpaper", data.message || "直前の壁紙に戻しました。");
    } catch {
      showNotification("MultiMonitor Wallpaper", "アプリに接続できませんでした。起動状態を確認してください。");
    }
    return;
  }

  let setOthersBlack = false;
  let devicePath = "";

  if (menuId.startsWith("set_only::")) {
    setOthersBlack = true;
    devicePath = menuId.slice("set_only::".length);
  } else if (menuId.startsWith("set::")) {
    devicePath = menuId.slice("set::".length);
  } else {
    return;
  }

  const srcUrl = info.srcUrl;
  if (!srcUrl) {
    showNotification("MultiMonitor Wallpaper", "画像 URL を取得できませんでした。");
    return;
  }

  let imageBase64 = null;
  try {
    imageBase64 = await fetchImageAsBase64(srcUrl);
  } catch {
    // ブラウザ側 fetch が失敗した場合はローカルアプリ側での直接ダウンロードにフォールバックする
    imageBase64 = null;
  }

  try {
    const res = await fetch(`${API_BASE}/set-wallpaper`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        monitorDevicePath: devicePath,
        imageBase64,
        imageUrl: srcUrl,
        setOthersBlack
      })
    });

    const data = await res.json();
    if (res.ok && data.ok) {
      showNotification("壁紙を設定しました", data.message || "壁紙を更新しました。");
    } else {
      showNotification("設定失敗", data.message || "壁紙の設定に失敗しました。");
    }
  } catch {
    showNotification("接続エラー", "MultiMonitor Wallpaper アプリが起動していない可能性があります。");
  }
});

chrome.runtime.onInstalled.addListener(() => {
  chrome.alarms.create("mmw_refresh_monitors", { periodInMinutes: 1 });
  rebuildContextMenus();
});

chrome.runtime.onStartup.addListener(() => {
  rebuildContextMenus();
});

chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm.name === "mmw_refresh_monitors") {
    rebuildContextMenus();
  }
});

const DB_NAME = "excboards-files";
const STORE = "files";
const DB_VERSION = 1;

const MAX_AGE_MS = 30 * 24 * 60 * 60 * 1000;

export interface CachedFile {
  dataURL: string;
  mimeType: string;
}

interface Entry extends CachedFile {
  key: string;
  lastUsed: number;
}

const cacheKey = (boardId: string, fileId: string) => `${boardId}:${fileId}`;

let dbPromise: Promise<IDBDatabase | null> | null = null;

function openDb(): Promise<IDBDatabase | null> {
  if (dbPromise) return dbPromise;
  dbPromise = new Promise<IDBDatabase | null>((resolve) => {
    try {
      const req = indexedDB.open(DB_NAME, DB_VERSION);
      req.onupgradeneeded = () => {
        const store = req.result.createObjectStore(STORE, { keyPath: "key" });
        store.createIndex("lastUsed", "lastUsed");
      };
      req.onsuccess = () => {
        const db = req.result;
        db.onversionchange = () => {
          db.close();
          dbPromise = null;
        };
        resolve(db);
        pruneStale(db);
      };
      req.onerror = () => resolve(null);
      req.onblocked = () => resolve(null);
    } catch {
      resolve(null);
    }
  });
  return dbPromise;
}

function txDone(tx: IDBTransaction): Promise<void> {
  return new Promise((resolve, reject) => {
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error);
    tx.onabort = () => reject(tx.error);
  });
}

function pruneStale(db: IDBDatabase) {
  try {
    const tx = db.transaction(STORE, "readwrite");
    const range = IDBKeyRange.upperBound(Date.now() - MAX_AGE_MS);
    const req = tx.objectStore(STORE).index("lastUsed").openCursor(range);
    req.onsuccess = () => {
      const cursor = req.result;
      if (!cursor) return;
      cursor.delete();
      cursor.continue();
    };
  } catch {}
}

export async function getCachedFiles(
  boardId: string,
  fileIds: string[]
): Promise<Map<string, CachedFile>> {
  const found = new Map<string, CachedFile>();
  if (fileIds.length === 0) return found;
  const db = await openDb();
  if (!db) return found;

  try {
    const tx = db.transaction(STORE, "readwrite");
    const store = tx.objectStore(STORE);
    const now = Date.now();
    for (const fileId of fileIds) {
      const req = store.get(cacheKey(boardId, fileId));
      req.onsuccess = () => {
        const entry = req.result as Entry | undefined;
        if (!entry) return;
        found.set(fileId, { dataURL: entry.dataURL, mimeType: entry.mimeType });
        store.put({ ...entry, lastUsed: now });
      };
    }
    await txDone(tx);
  } catch {}
  return found;
}

export async function putCachedFiles(
  boardId: string,
  files: { id: string; dataURL: string; mimeType: string }[]
): Promise<void> {
  if (files.length === 0) return;
  const db = await openDb();
  if (!db) return;

  try {
    const tx = db.transaction(STORE, "readwrite");
    const store = tx.objectStore(STORE);
    const now = Date.now();
    for (const file of files) {
      const entry: Entry = {
        key: cacheKey(boardId, file.id),
        dataURL: file.dataURL,
        mimeType: file.mimeType,
        lastUsed: now,
      };
      store.put(entry);
    }
    await txDone(tx);
  } catch {}
}

export async function clearFileCache(): Promise<void> {
  const db = await openDb();
  if (!db) return;
  try {
    const tx = db.transaction(STORE, "readwrite");
    tx.objectStore(STORE).clear();
    await txDone(tx);
  } catch {}
}

import http from 'k6/http';
import { BASE_URL } from './config.js';
import { authed } from './auth.js';

// Builds and mutates Excalidraw scenes shaped like the frontend's serializeAsJSON(..., "database")
// output: {type, version, source, elements, appState, files}. Elements carry no binary data.

const TYPES = ['rectangle', 'ellipse', 'diamond', 'arrow', 'text'];

function rand(n) {
  return Math.floor(Math.random() * n);
}

function nonce() {
  return rand(2 ** 31);
}

export function randomId(len = 21) {
  const chars = 'ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-';
  let s = '';
  for (let i = 0; i < len; i++) s += chars[rand(chars.length)];
  return s;
}

export function newElement() {
  const type = TYPES[rand(TYPES.length)];
  const el = {
    id: randomId(),
    type,
    x: rand(2000),
    y: rand(2000),
    width: 50 + rand(300),
    height: 50 + rand(200),
    angle: 0,
    strokeColor: '#1e1e1e',
    backgroundColor: 'transparent',
    fillStyle: 'solid',
    strokeWidth: 2,
    strokeStyle: 'solid',
    roughness: 1,
    opacity: 100,
    groupIds: [],
    frameId: null,
    roundness: null,
    seed: nonce(),
    version: 1,
    versionNonce: nonce(),
    isDeleted: false,
    boundElements: null,
    updated: Date.now(),
    link: null,
    locked: false,
  };
  if (type === 'text') {
    Object.assign(el, {
      text: 'load test ' + randomId(6),
      fontSize: 20,
      fontFamily: 5,
      textAlign: 'left',
      verticalAlign: 'top',
      containerId: null,
      originalText: 'load test',
      autoResize: true,
      lineHeight: 1.25,
    });
  }
  if (type === 'arrow') {
    Object.assign(el, {
      points: [[0, 0], [el.width, el.height]],
      startBinding: null,
      endBinding: null,
      startArrowhead: null,
      endArrowhead: 'arrow',
      elbowed: false,
    });
  }
  return el;
}

export function newScene(count) {
  const elements = [];
  for (let i = 0; i < count; i++) elements.push(newElement());
  return elements;
}

// Simulates one editing burst: moves/resizes a few elements, sometimes adds or deletes one.
// Returns the changed elements (what the client would broadcast).
export function mutate(elements, changes = 1 + rand(3)) {
  const changed = [];
  for (let i = 0; i < changes; i++) {
    const roll = Math.random();
    if (roll < 0.1 || elements.length === 0) {
      const el = newElement();
      elements.push(el);
      changed.push(el);
      continue;
    }
    const el = elements[rand(elements.length)];
    if (roll < 0.15) el.isDeleted = true;
    else {
      el.x += rand(40) - 20;
      el.y += rand(40) - 20;
    }
    el.version += 1;
    el.versionNonce = nonce();
    el.updated = Date.now();
    changed.push(el);
  }
  return changed;
}

export function serialize(elements) {
  return JSON.stringify({
    type: 'excalidraw',
    version: 2,
    source: 'excboards-loadtest',
    elements,
    appState: { gridSize: 20, viewBackgroundColor: '#ffffff' },
    files: {},
  });
}

// The server only compares SceneHash with the stored BoardHash (equal = skip the write), so any
// fresh non-zero value forces a real save. Kept within JS safe-integer range.
function sceneHash() {
  return 1 + rand(Number.MAX_SAFE_INTEGER - 1);
}

export function getScene(boardId) {
  return authed((p) => http.get(`${BASE_URL}/api/boards/${boardId}/scene`, p), {
    tags: { name: 'GET /api/boards/{id}/scene', kind: 'read' },
  });
}

// Mirrors excboards-frontend/src/features/boards/api.ts saveScene: multipart PUT.
export function saveScene(boardId, elements) {
  const body = {
    Scene: http.file(serialize(elements), 'scene.json', 'application/json'),
    SceneHash: String(sceneHash()),
    Kind: 'Incremental',
  };
  return authed((p) => http.put(`${BASE_URL}/api/boards/${boardId}/scene`, body, p), {
    tags: { name: 'PUT /api/boards/{id}/scene', kind: 'save' },
  });
}

// Returns the elements of a stored scene, or null when there is none yet (404).
export function loadElements(boardId) {
  const res = getScene(boardId);
  if (res.status !== 200) return null;
  try {
    const data = res.json();
    return Array.isArray(data.elements) ? data.elements : [];
  } catch (_) {
    return [];
  }
}

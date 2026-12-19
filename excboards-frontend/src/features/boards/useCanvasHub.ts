import { useCallback, useEffect, useRef } from "react";
import { HubConnectionState, type HubConnection } from "@microsoft/signalr";
import type { OrderedExcalidrawElement } from "@excalidraw/excalidraw/element/types";
import { createCanvasHubConnection } from "@/lib/signalr";

const BROADCAST_MAX_BYTES = 28_000;
// ~25 Hz — onChange fires every frame while dragging; peers don't need 60 msg/s.
const BROADCAST_INTERVAL_MS = 40;
// Cursor moves fire per mousemove; ~20 Hz keeps remote cursors smooth enough.
const POINTER_INTERVAL_MS = 50;
// Server prunes presence entries not refreshed within 90s (crashed replica).
const HEARTBEAT_INTERVAL_MS = 30_000;
const encoder = new TextEncoder();

export interface PresenceUser {
  userId: string;
  username: string;
  avatarUrl: string;
}

export interface PresenceSnapshot {
  users: { connectionId: string; user: PresenceUser }[];
  anonymousCount: number;
}

export interface PointerPayload {
  x: number;
  y: number;
  tool: "pointer" | "laser";
  button: "up" | "down";
  selectedElementIds: string[];
}

export interface PresenceHandlers {
  /** Full roster (excluding this connection), on every (re)join. */
  onSnapshot: (snapshot: PresenceSnapshot) => void;
  onUserJoined: (connectionId: string, user: PresenceUser) => void;
  onUserLeft: (connectionId: string) => void;
  onPointerUpdated: (connectionId: string, pointer: PointerPayload) => void;
  onViewerCount: (count: number) => void;
  /** The board's realtime opt-in was toggled; refetch the board to re-evaluate the gate. */
  onRealtimeChanged?: (enabled: boolean) => void;
}

function sendElements(
  connection: HubConnection | null,
  boardId: string,
  elements: OrderedExcalidrawElement[]
) {
  if (
    elements.length === 0 ||
    !connection ||
    connection.state !== HubConnectionState.Connected
  )
    return;

  // Oversized frame would kill the connection — skip it. The caller's
  // debounced scene save + the SceneSaved signal bring peers back in sync.
  if (encoder.encode(JSON.stringify(elements)).length > BROADCAST_MAX_BYTES) {
    console.warn("Skipping oversized element broadcast");
    return;
  }

  connection.invoke("BroadcastElements", boardId, elements).catch((err) => {
    console.error("Failed to broadcast elements", err);
  });
}

export function useCanvasHub(
  boardId: string | undefined,
  onElementsUpdated: (elements: OrderedExcalidrawElement[]) => void,
  onSceneSaved: (sceneHash: number, kind: string) => void,
  presence: PresenceHandlers,
  enabled = true,
  /** Anonymous connections can't send pointers (server-side [Authorize]). */
  canSendPointer = false
) {
  const connectionRef = useRef<HubConnection | null>(null);
  const onElementsUpdatedRef = useRef(onElementsUpdated);
  onElementsUpdatedRef.current = onElementsUpdated;
  const onSceneSavedRef = useRef(onSceneSaved);
  onSceneSavedRef.current = onSceneSaved;
  const presenceRef = useRef(presence);
  presenceRef.current = presence;
  const canSendPointerRef = useRef(canSendPointer);
  canSendPointerRef.current = canSendPointer;
  const pendingPointerRef = useRef<PointerPayload | null>(null);
  const pointerTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  // Changes waiting for the next throttle tick, keyed by element id so only
  // the latest version of each element is sent.
  const pendingRef = useRef(new Map<string, OrderedExcalidrawElement>());
  const throttleTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  const takePending = () => {
    const elements = [...pendingRef.current.values()];
    pendingRef.current.clear();
    return elements;
  };

  useEffect(() => {
    if (!boardId || !enabled) return;

    const connection = createCanvasHubConnection();
    connectionRef.current = connection;

    connection.on("ElementsUpdated", (elements: OrderedExcalidrawElement[]) => {
      onElementsUpdatedRef.current(elements);
    });

    // A collaborator persisted the whole scene (e.g. loaded a file) — the socket
    // just carries the hash; the receiver refetches the scene from storage.
    connection.on("SceneSaved", (sceneHash: number, kind: string) => {
      onSceneSavedRef.current(sceneHash, kind);
    });

    connection.on("UserJoined", (connectionId: string, user: PresenceUser) => {
      presenceRef.current.onUserJoined(connectionId, user);
    });
    connection.on("UserLeft", (connectionId: string) => {
      presenceRef.current.onUserLeft(connectionId);
    });
    connection.on(
      "PointerUpdated",
      (connectionId: string, pointer: PointerPayload) => {
        presenceRef.current.onPointerUpdated(connectionId, pointer);
      }
    );
    connection.on("ViewerCountChanged", (count: number) => {
      presenceRef.current.onViewerCount(count);
    });
    connection.on("RealtimeChanged", (enabled: boolean) => {
      presenceRef.current.onRealtimeChanged?.(enabled);
    });

    let cancelled = false;

    const join = () =>
      connection
        .invoke<PresenceSnapshot>("JoinRoom", boardId)
        .then((snapshot) => {
          if (!cancelled) presenceRef.current.onSnapshot(snapshot);
        });

    // Automatic reconnect gets a new connection id, and group membership was
    // tied to the old one — rejoin or we silently stop receiving updates.
    // The server drops the old id's presence in OnDisconnectedAsync.
    connection.onreconnected(() => {
      if (cancelled) return;
      join().catch((err) => {
        console.error("Failed to rejoin board room", err);
      });
    });

    const startPromise = connection
      .start()
      .then(() => {
        if (cancelled) return;
        return join();
      })
      .catch((err) => {
        if (!cancelled) console.error("Failed to join board room", err);
      });

    const heartbeat = setInterval(() => {
      if (connection.state !== HubConnectionState.Connected) return;
      connection.invoke("Heartbeat", boardId).catch(() => undefined);
    }, HEARTBEAT_INTERVAL_MS);

    return () => {
      cancelled = true;
      clearInterval(heartbeat);
      if (pointerTimerRef.current) {
        clearTimeout(pointerTimerRef.current);
        pointerTimerRef.current = null;
      }
      pendingPointerRef.current = null;
      // Flush the trailing batch so peers see where the element ended up.
      if (throttleTimerRef.current) {
        clearTimeout(throttleTimerRef.current);
        throttleTimerRef.current = null;
      }
      sendElements(connection, boardId, takePending());
      connectionRef.current = null;
      startPromise.finally(() => {
        connection
          .invoke("LeaveRoom", boardId)
          .catch(() => undefined)
          .finally(() => connection.stop());
      });
    };
  }, [boardId, enabled]);

  // Throttled: the first change goes out immediately, then at most one batch
  // per BROADCAST_INTERVAL_MS until changes stop.
  const broadcastElements = useCallback(
    (elements: OrderedExcalidrawElement[]) => {
      if (!boardId) return;

      for (const el of elements) pendingRef.current.set(el.id, el);
      if (throttleTimerRef.current) return;

      sendElements(connectionRef.current, boardId, takePending());

      const tick = () => {
        if (pendingRef.current.size === 0) {
          throttleTimerRef.current = null;
          return;
        }
        sendElements(connectionRef.current, boardId, takePending());
        throttleTimerRef.current = setTimeout(tick, BROADCAST_INTERVAL_MS);
      };
      throttleTimerRef.current = setTimeout(tick, BROADCAST_INTERVAL_MS);
    },
    [boardId]
  );

  // Throttled like broadcastElements, but only the latest position matters.
  const broadcastPointer = useCallback(
    (pointer: PointerPayload) => {
      if (!boardId || !canSendPointerRef.current) return;

      pendingPointerRef.current = pointer;
      if (pointerTimerRef.current) return;

      const send = () => {
        const next = pendingPointerRef.current;
        pendingPointerRef.current = null;
        const connection = connectionRef.current;
        if (
          !next ||
          !connection ||
          connection.state !== HubConnectionState.Connected
        )
          return;
        connection.invoke("UpdatePointer", boardId, next).catch(() => undefined);
      };

      send();
      const tick = () => {
        if (!pendingPointerRef.current) {
          pointerTimerRef.current = null;
          return;
        }
        send();
        pointerTimerRef.current = setTimeout(tick, POINTER_INTERVAL_MS);
      };
      pointerTimerRef.current = setTimeout(tick, POINTER_INTERVAL_MS);
    },
    [boardId]
  );

  return { broadcastElements, broadcastPointer };
}

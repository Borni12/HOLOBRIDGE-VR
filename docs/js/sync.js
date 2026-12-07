/**
 * Dual-Mode Smart Sync Layer
 * - Uses Socket.io when served by local Node.js server (server.js)
 * - Silently falls back to BroadcastChannel('holobridge-sync') + in-memory state on GitHub Pages
 */
export class HoloSync {
  constructor(onStateUpdate) {
    this.onStateUpdate = onStateUpdate;
    this.mode = 'local-broadcast';
    this.socket = null;
    this.channel = typeof BroadcastChannel !== 'undefined'
      ? new BroadcastChannel('holobridge-sync')
      : null;

    this.state = {
      vrHand: { x: 0.6, y: 3.4, z: 0.6 },
      selectedTargetId: null,
      peeledWallIds: [],
      futureTime: 0.0,
      ghostBarrier: {
        active: false,
        x: 0.0,
        y: 3.2,
        z: 0.0,
        status: 'pending'
      },
      blockedFloorFrom: null
    };

    if (this.channel) {
      this.channel.onmessage = (ev) => {
        if (ev.data && ev.data.type === 'sync') {
          this._applyIncoming(ev.data.state);
        }
      };
    }

    this._initTransport();
  }

  async _initTransport() {
    const host = window.location.hostname;
    const port = window.location.port;
    const isStaticHost =
      window.location.protocol === 'file:' ||
      host.endsWith('github.io') ||
      host.endsWith('netlify.app') ||
      host.endsWith('vercel.app') ||
      (port && port !== '3000');

    if (isStaticHost) {
      this.mode = 'github-pages-static';
      this.onStateUpdate(this.state, this.mode);
      return;
    }

    // Probe Socket.io only when running locally or on custom server
    try {
      const resp = await fetch('/socket.io/socket.io.js', { method: 'HEAD' });
      if (!resp.ok) throw new Error('No Socket.io');
      await this._loadScript('/socket.io/socket.io.js');
      if (typeof window.io === 'function') {
        this.socket = window.io();
        this.mode = 'socket.io';
        this.socket.on('state:init', (s) => this._applyIncoming(s));
        this.socket.on('state:sync', (s) => this._applyIncoming(s));
        this.onStateUpdate(this.state, this.mode);
        return;
      }
    } catch {
      // Silent fallback to BroadcastChannel + in-memory state
    }

    this.mode = 'static-fallback';
    this.onStateUpdate(this.state, this.mode);
  }

  _loadScript(src) {
    return new Promise((resolve, reject) => {
      const s = document.createElement('script');
      s.src = src;
      s.onload = resolve;
      s.onerror = reject;
      document.head.appendChild(s);
    });
  }

  _applyIncoming(nextState) {
    this.state = {
      ...this.state,
      ...nextState,
      vrHand: { ...this.state.vrHand, ...(nextState.vrHand || {}) },
      ghostBarrier: { ...this.state.ghostBarrier, ...(nextState.ghostBarrier || {}) }
    };
    this.onStateUpdate(this.state, this.mode);
  }

  patch(partial) {
    this.state = {
      ...this.state,
      ...partial,
      vrHand: partial.vrHand ? { ...this.state.vrHand, ...partial.vrHand } : this.state.vrHand,
      ghostBarrier: partial.ghostBarrier
        ? { ...this.state.ghostBarrier, ...partial.ghostBarrier }
        : this.state.ghostBarrier
    };

    if (this.socket && this.socket.connected) {
      this.socket.emit('state:patch', partial);
    } else if (this.channel) {
      this.channel.postMessage({ type: 'sync', state: this.state });
    }

    this.onStateUpdate(this.state, this.mode);
  }

  reset() {
    const fresh = {
      vrHand: { x: 0.6, y: 3.4, z: 0.6 },
      selectedTargetId: null,
      peeledWallIds: [],
      futureTime: 0.0,
      ghostBarrier: { active: false, x: 0.0, y: 3.2, z: 0.0, status: 'pending' },
      blockedFloorFrom: null
    };
    if (this.socket && this.socket.connected) {
      this.socket.emit('state:reset');
    } else if (this.channel) {
      this.channel.postMessage({ type: 'sync', state: fresh });
    }
    this._applyIncoming(fresh);
  }
}

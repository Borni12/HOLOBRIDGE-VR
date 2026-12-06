const express = require('express');
const http = require('http');
const path = require('path');
const { Server } = require('socket.io');

const app = express();
const server = http.createServer(app);
const io = new Server(server, {
  cors: { origin: '*' }
});

const PORT = process.env.PORT || 3000;
const DOCS_DIR = path.join(__dirname, 'docs');

// Serve static frontend from docs/
app.use(express.static(DOCS_DIR));

// Authoritative shared spatial state
let sharedState = {
  vrHand: { x: 0.6, y: 3.4, z: 0.6 },
  selectedTargetId: null,
  peeledWallIds: [],
  futureTime: 0.0,
  ghostBarrier: {
    active: false,
    x: 0.0,
    y: 3.2,
    z: 0.0,
    status: 'pending' // 'pending' | 'committed' | 'rejected'
  },
  blockedFloorFrom: null
};

io.on('connection', (socket) => {
  // Send full current state to newly joined client
  socket.emit('state:init', sharedState);

  socket.on('state:patch', (patch) => {
    sharedState = {
      ...sharedState,
      ...patch,
      vrHand: patch.vrHand ? { ...sharedState.vrHand, ...patch.vrHand } : sharedState.vrHand,
      ghostBarrier: patch.ghostBarrier
        ? { ...sharedState.ghostBarrier, ...patch.ghostBarrier }
        : sharedState.ghostBarrier
    };
    socket.broadcast.emit('state:sync', sharedState);
  });

  socket.on('state:reset', () => {
    sharedState = {
      vrHand: { x: 0.6, y: 3.4, z: 0.6 },
      selectedTargetId: null,
      peeledWallIds: [],
      futureTime: 0.0,
      ghostBarrier: { active: false, x: 0.0, y: 3.2, z: 0.0, status: 'pending' },
      blockedFloorFrom: null
    };
    io.emit('state:sync', sharedState);
  });
});

server.listen(PORT, '0.0.0.0', () => {
  console.log(`HoloBridge Space-Peel Server running at http://localhost:${PORT}/`);
});

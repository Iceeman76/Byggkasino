const app = document.getElementById("app");
const loadingProgress = app.querySelector(".loading-screen progress");

if (loadingProgress) {
  const root = document.documentElement;
  const observer = new MutationObserver(() => {
    if (!loadingProgress.isConnected) {
      observer.disconnect();
      return;
    }

    const percentage = parseFloat(root.style.getPropertyValue("--blazor-load-percentage"));
    if (Number.isFinite(percentage)) loadingProgress.value = percentage;
  });

  observer.observe(root, { attributes: true, attributeFilter: ["style"] });
  observer.observe(app, { childList: true });
}

const placeSound = new Audio(new URL("audio/card-place-1.ogg", document.baseURI));
const captureSound = new Audio(new URL("audio/card-slide-1.ogg", document.baseURI));
const shuffleSound = new Audio(new URL("audio/card-shuffle.wav", document.baseURI));
const sweepSound = new Audio(new URL("audio/sweep-fanfare.wav", document.baseURI));
const dealSound = new Audio(captureSound.src);
placeSound.preload = "auto";
captureSound.preload = "auto";
shuffleSound.preload = "auto";
sweepSound.preload = "auto";
dealSound.preload = "auto";
dealSound.volume = 0.4;

function playSound(sound) {
  sound.currentTime = 0;
  sound.play().catch(() => {});
}

async function dealCards(table, speed) {
  refreshBoard();
  const opening = table.dataset.dealing === "opening";
  const boardCards = opening ? [...table.querySelectorAll(".board > .playing-card")] : [];
  const handCards = [...table.querySelectorAll(".hand-zone .playing-card")];
  const cards = [...handCards.slice(0, 2), ...boardCards.slice(0, 2), ...handCards.slice(2), ...boardCards.slice(2)];
  const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)").matches;

  if (cards.length === 0 || reducedMotion || speed === "Direct") {
    if (!opening && table.dataset.dealSound === "true") playSound(dealSound);
    return;
  }

  const deck = table.querySelector(".dealer-deck").getBoundingClientRect();
  const [duration, interval, openingLeadIn, handLeadIn] = {
    Slow: [460, 135, 320, 140],
    Normal: [320, 85, 220, 90],
    Fast: [220, 48, 110, 90]
  }[speed];
  const leadIn = opening ? openingLeadIn : handLeadIn;

  const flights = cards.map((card, index) => {
    const target = card.getBoundingClientRect();
    const x = deck.left + (deck.width - target.width) / 2 - target.left;
    const y = deck.top + (deck.height - target.height) / 2 - target.top;
    const delay = leadIn + index * interval;
    const animation = card.animate([
      { transform: `translate(${x}px, ${y}px) rotate(9deg) scale(0.55)`, opacity: 0, offset: 0 },
      { opacity: 1, offset: 0.12 },
      { transform: "none", opacity: 1, offset: 1 }
    ], { duration, delay, easing: "cubic-bezier(.22,.75,.32,1)", fill: "both" });
    const timer = setTimeout(() => {
      if (table.isConnected && table.dataset.dealSound === "true") playSound(dealSound);
    }, delay);

    return { animation, timer };
  });

  const observer = new MutationObserver(() => {
    if (table.hasAttribute("data-dealing")) return;
    observer.disconnect();
    for (const { animation, timer } of flights) {
      clearTimeout(timer);
      animation.cancel();
    }
  });
  observer.observe(table, { attributes: true, attributeFilter: ["data-dealing"] });

  await Promise.allSettled(flights.map(({ animation }) => animation.finished));
}

const boardPieces = ":scope > :is(.playing-card, .build-card, .computer-played-card)";
const dropTargetSelector = "button[data-board-entry]:not(:disabled)";
const dropTargetMargin = 12;
let handDrag;
let boardDrop;
let highlightedTarget;
let boardDrag;
let currentBoard;
let layoutWidth;
let slotPositions = new Map();
const boardSize = new ResizeObserver(() => {
  if (currentBoard?.clientWidth !== layoutWidth) refreshBoard();
});
const boardChanges = new MutationObserver(refreshBoard);
boardChanges.observe(app, { childList: true, subtree: true, attributes: true, attributeFilter: ["data-board-slot", "data-board-x", "data-board-y"] });

function boardMetrics(board) {
  const style = getComputedStyle(board);
  return {
    width: parseFloat(style.getPropertyValue("--card-width")),
    height: parseFloat(style.getPropertyValue("--card-height")),
    columnGap: parseFloat(style.columnGap),
    rowGap: parseFloat(style.rowGap)
  };
}

function intersects(first, second, width, height) {
  return first.x < second.x + width && first.x + width > second.x
    && first.y < second.y + height && first.y + height > second.y;
}

function refreshBoard() {
  const board = app.querySelector(".board");

  if (board !== currentBoard) {
    boardSize.disconnect();
    slotPositions.clear();
    currentBoard = board;
    if (board) boardSize.observe(board);
  }

  if (!board) return;

  const pieces = [...board.querySelectorAll(boardPieces)];
  const { width, height, columnGap, rowGap } = boardMetrics(board);
  layoutWidth = board.clientWidth;
  const maxX = Math.max(0, layoutWidth - width);
  const columns = Math.floor(maxX / (width + columnGap)) + 1;
  const occupied = [];
  const unplaced = new Set(pieces);
  const nextSlots = new Map();

  function isFree(position) {
    return occupied.every(other => !intersects(position, other, width, height));
  }

  function place(piece, position) {
    piece.style.setProperty("--board-x", `${position.x}px`);
    piece.style.setProperty("--board-y", `${position.y}px`);
    occupied.push(position);
    unplaced.delete(piece);
    if (piece.dataset.boardSlot !== undefined) nextSlots.set(piece.dataset.boardSlot, position);
  }

  for (const piece of pieces) {
    if (piece.dataset.boardX === undefined) continue;

    const position = { x: Math.min(Number(piece.dataset.boardX), maxX), y: Number(piece.dataset.boardY) };
    if (isFree(position)) place(piece, position);
  }

  for (const piece of unplaced) {
    const previous = slotPositions.get(piece.dataset.boardSlot);
    if (piece.matches(".build-card") && previous && previous.x <= maxX && isFree(previous)) place(piece, previous);
  }

  let slot = 0;
  for (const piece of unplaced) {
    let position;
    do {
      position = { x: (slot % columns) * (width + columnGap), y: Math.floor(slot / columns) * (height + rowGap) };
      slot++;
    } while (!isFree(position));
    place(piece, position);
  }

  slotPositions = nextSlots;
  const bottom = occupied.reduce((edge, position) => Math.max(edge, position.y + height), height);
  board.style.setProperty("--board-content-height", `${bottom}px`);
  board.dataset.positioned = "";
}

function startBoardDrag(board, piece, event) {
  const bounds = piece.getBoundingClientRect();
  return { board, piece, width: bounds.width, height: bounds.height, grabX: event.clientX - bounds.left, grabY: event.clientY - bounds.top };
}

function containsDropPoint(bounds, event) {
  return event.clientX >= bounds.left && event.clientX < bounds.right
    && event.clientY >= bounds.top && event.clientY < bounds.bottom;
}

function boardLanding(drag, event) {
  const { board, piece, grabX, grabY } = drag;
  if (!board.isConnected || piece.disabled) return null;

  const bounds = board.getBoundingClientRect();
  if (!containsDropPoint(bounds, event)) return null;

  const { width, height } = boardMetrics(board);
  const position = {
    x: Math.round(Math.max(0, Math.min(board.clientWidth - width, event.clientX - bounds.left - grabX))),
    y: Math.round(Math.max(0, Math.min(board.clientHeight - height, event.clientY - bounds.top - grabY)))
  };

  for (const other of board.querySelectorAll(boardPieces)) {
    if (other === piece) continue;

    const occupied = { x: other.offsetLeft, y: other.offsetTop };
    if (intersects(position, occupied, width, height)) return null;
  }

  return position;
}

function handDropTarget(event) {
  const { board, width, height, grabX, grabY } = handDrag;
  if (!board.isConnected) return null;

  const directTarget = event.target.closest(dropTargetSelector);
  if (directTarget?.parentElement === board) return directTarget;

  if (!containsDropPoint(board.getBoundingClientRect(), event)) return null;

  const left = event.clientX - grabX;
  const top = event.clientY - grabY;
  let overlapTarget = null;
  let largestOverlap = width * height / 5;
  let nearbyTarget = null;
  let closestDistance = dropTargetMargin ** 2;

  for (const target of board.querySelectorAll(`:scope > ${dropTargetSelector}`)) {
    const bounds = target.getBoundingClientRect();
    const overlapWidth = Math.max(0, Math.min(left + width, bounds.right) - Math.max(left, bounds.left));
    const overlapHeight = Math.max(0, Math.min(top + height, bounds.bottom) - Math.max(top, bounds.top));
    const overlap = overlapWidth * overlapHeight;
    if (overlap > largestOverlap) {
      largestOverlap = overlap;
      overlapTarget = target;
    }

    const dx = Math.max(bounds.left - event.clientX, event.clientX - bounds.right, 0);
    const dy = Math.max(bounds.top - event.clientY, event.clientY - bounds.bottom, 0);
    const distance = dx ** 2 + dy ** 2;
    if (distance <= closestDistance) {
      closestDistance = distance;
      nearbyTarget = target;
    }
  }

  return overlapTarget ?? nearbyTarget;
}

function highlightDropTarget(target) {
  if (target !== highlightedTarget) {
    highlightedTarget?.classList.remove("drop-target");
    highlightedTarget = target;
  }

  target?.classList.add("drop-target");
}

function finishDrag() {
  highlightDropTarget(null);
  handDrag = null;
  boardDrag?.piece.classList.remove("dragging-board-piece");
  boardDrag = null;
}

document.addEventListener("dragstart", event => {
  finishDrag();
  const piece = event.target.closest('.board > button[data-board-entry][draggable="true"]');
  if (piece) {
    boardDrag = startBoardDrag(piece.parentElement, piece, event);
    event.dataTransfer.setData("text/plain", piece.getAttribute("aria-label") ?? piece.querySelector(".build-value").textContent);
    event.dataTransfer.effectAllowed = "move";
    piece.classList.add("dragging-board-piece");
    return;
  }

  const card = event.target.closest(".hand-zone .playing-card[draggable='true']");
  if (!card) return;

  const board = card.closest(".active-table")?.querySelector(".board");
  if (!board) return;

  handDrag = startBoardDrag(board, card, event);
  event.dataTransfer.setData("text/plain", card.getAttribute("aria-label"));
  event.dataTransfer.effectAllowed = "move";
});

document.addEventListener("dragover", event => {
  if (boardDrag) {
    event.preventDefault();
    event.stopPropagation();
    event.dataTransfer.dropEffect = boardLanding(boardDrag, event) ? "move" : "none";
    return;
  }

  if (!handDrag) return;

  const target = handDropTarget(event);
  highlightDropTarget(target);
  if (target || containsDropPoint(handDrag.board.getBoundingClientRect(), event)) {
    event.preventDefault();
    const canLayOut = !target && handDrag.piece.hasAttribute("data-can-lay-out") && boardLanding(handDrag, event);
    event.dataTransfer.dropEffect = target || canLayOut ? "move" : "none";
  }
}, true);

document.addEventListener("drop", event => {
  if (boardDrag) {
    event.preventDefault();
    event.stopPropagation();
    const position = boardLanding(boardDrag, event);
    if (position) {
      boardDrop?.invokeMethodAsync("MoveBoardEntry", Number(boardDrag.piece.dataset.boardEntry), position.x, position.y);
    }
    finishDrag();
    return;
  }

  if (!handDrag) return;

  const { piece } = handDrag;
  const target = handDropTarget(event);
  const position = target || !piece.hasAttribute("data-can-lay-out") ? null : boardLanding(handDrag, event);
  finishDrag();

  if (target || position) event.preventDefault();
  if (target) {
    boardDrop?.invokeMethodAsync("PlayDroppedCardOnEntry", Number(piece.dataset.cardSuit), Number(piece.dataset.cardRank), Number(target.dataset.boardEntry));
  } else if (position) {
    boardDrop?.invokeMethodAsync("LayOutDroppedCard", Number(piece.dataset.cardSuit), Number(piece.dataset.cardRank), position.x, position.y);
  }
}, true);

document.addEventListener("dragend", finishDrag);

window.byggkasino = {
  get: key => localStorage.getItem("byggkasino:" + key),
  save: (key, value) => localStorage.setItem("byggkasino:" + key, value),
  play: (capture = false) => playSound(capture ? captureSound : placeSound),
  shuffle: () => playSound(shuffleSound),
  deal: dealCards,
  registerBoardDrop: component => { boardDrop = component; },
  sweep: () => playSound(sweepSound),
  download: (name, content) => {
    const url = URL.createObjectURL(new Blob([content], { type: "application/json" }));
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = name;
    anchor.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
};

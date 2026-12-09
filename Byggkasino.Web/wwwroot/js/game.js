const placeSound = new Audio(new URL("audio/card-place-1.ogg", document.baseURI));
const captureSound = new Audio(new URL("audio/card-slide-1.ogg", document.baseURI));
const shuffleSound = new Audio(new URL("audio/card-shuffle.wav", document.baseURI));
const sweepSound = new Audio(new URL("audio/sweep-fanfare.wav", document.baseURI));
placeSound.preload = "auto";
captureSound.preload = "auto";
shuffleSound.preload = "auto";
sweepSound.preload = "auto";

function playSound(sound) {
  sound.currentTime = 0;
  sound.play().catch(() => {});
}

const dropTolerance = 12;
let dragBoard;
let highlightedTarget;

function findDropTarget(event) {
  if (!dragBoard?.isConnected) return null;

  const directTarget = event.target.closest("button:not(:disabled)");
  if (directTarget?.parentElement === dragBoard) return directTarget;

  let closestTarget = null;
  let closestDistance = dropTolerance ** 2;

  for (const target of dragBoard.querySelectorAll(":scope > button:not(:disabled)")) {
    const bounds = target.getBoundingClientRect();
    const dx = Math.max(bounds.left - event.clientX, event.clientX - bounds.right, 0);
    const dy = Math.max(bounds.top - event.clientY, event.clientY - bounds.bottom, 0);
    const distance = dx * dx + dy * dy;

    if (distance <= closestDistance) {
      closestDistance = distance;
      closestTarget = target;
    }
  }

  return closestTarget;
}

function highlightDropTarget(target) {
  if (target === highlightedTarget) return;

  highlightedTarget?.classList.remove("drop-target");
  target?.classList.add("drop-target");
  highlightedTarget = target;
}

function finishDrag() {
  highlightDropTarget(null);
  dragBoard = null;
}

document.addEventListener("dragstart", event => {
  const card = event.target.closest(".hand-zone .playing-card[draggable='true']");
  if (!card) return;

  dragBoard = card.closest(".active-table")?.querySelector(".board");
  event.dataTransfer.setData("text/plain", card.getAttribute("aria-label"));
  event.dataTransfer.effectAllowed = "move";
});

document.addEventListener("dragover", event => {
  if (!dragBoard) return;

  const target = findDropTarget(event);
  highlightDropTarget(target);
  if (target) {
    event.preventDefault();
    event.dataTransfer.dropEffect = "move";
  }
}, true);

document.addEventListener("drop", event => {
  if (!dragBoard) return;

  const target = findDropTarget(event);
  finishDrag();
  if (!target) return;

  event.preventDefault();
  if (!target.contains(event.target)) {
    target.dispatchEvent(new DragEvent("drop", {
      bubbles: true,
      cancelable: true,
      dataTransfer: event.dataTransfer,
      clientX: event.clientX,
      clientY: event.clientY
    }));
  }
}, true);

document.addEventListener("dragend", finishDrag);

window.byggkasino = {
  get: key => localStorage.getItem("byggkasino:" + key),
  save: (key, value) => localStorage.setItem("byggkasino:" + key, value),
  play: (capture = false) => playSound(capture ? captureSound : placeSound),
  shuffle: () => playSound(shuffleSound),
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

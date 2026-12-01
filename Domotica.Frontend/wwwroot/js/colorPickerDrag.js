// Drag functionality for color picker modal
(function () {
    let activeElement = null;
    let isMoving = false;
    let initialX = 0;
    let initialY = 0;

    const observer = new MutationObserver(() => {
        const header = document.querySelector('.color-picker-header');
        if (header && !header._dragInitialized) {
            header._dragInitialized = true;
            header.addEventListener('mousedown', startDrag);
        }
    });

    observer.observe(document.body, { childList: true, subtree: true });

    function startDrag(e) {
        // Ignorar clic en el botón de cierre
        if (e.target.closest('button')) return;

        // El contenedor draggable es el padre del header
        activeElement = e.currentTarget.parentElement;
        if (!activeElement) return;

        // Si aún tiene transform centrado, quitarlo y fijar posición actual
        const rect = activeElement.getBoundingClientRect();
        activeElement.style.transform = 'none';
        activeElement.style.left = rect.left + 'px';
        activeElement.style.top  = rect.top  + 'px';

        isMoving = true;
        initialX = e.clientX - rect.left;
        initialY = e.clientY - rect.top;
        activeElement.style.cursor = 'grabbing';
        e.preventDefault();
    }

    document.addEventListener('mousemove', (e) => {
        if (!isMoving || !activeElement) return;
        activeElement.style.left = (e.clientX - initialX) + 'px';
        activeElement.style.top  = (e.clientY - initialY) + 'px';
    });

    document.addEventListener('mouseup', () => {
        if (activeElement) activeElement.style.cursor = '';
        isMoving = false;
        activeElement = null;
    });
})();

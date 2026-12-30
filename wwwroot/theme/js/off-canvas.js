(() => {
  const toggle = document.querySelector('[data-toggle="offcanvas"]');
  const sidebar = toggle && document.getElementById(toggle.getAttribute('aria-controls'));
  if (!sidebar) return;

  const setOpen = (open) => {
    sidebar.classList.toggle('active', open);
    toggle.setAttribute('aria-expanded', String(open));
  };

  toggle.addEventListener('click', () => setOpen(!sidebar.classList.contains('active')));
  document.addEventListener('click', (event) => {
    if (!sidebar.contains(event.target) && !toggle.contains(event.target)) {
      setOpen(false);
    }
  });
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && sidebar.classList.contains('active')) {
      setOpen(false);
      toggle.focus();
    }
  });
  window.matchMedia('(min-width: 992px)').addEventListener('change', () => setOpen(false));
})();

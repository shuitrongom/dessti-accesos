// Aplica el tema antes de pintar la página para evitar el destello de tema incorrecto.
// Archivo externo (no en línea) para ser compatible con una política CSP estricta.
// Debe replicar la lógica de src/lib/theme.tsx (modos light, dark, auto por horario y system).
; (function () {
  function minutes(time) {
    var parts = String(time).split(':')
    return Number(parts[0]) * 60 + Number(parts[1])
  }
  function valid(time) {
    return /^([01]\d|2[0-3]):[0-5]\d$/.test(time)
  }
  try {
    var stored = localStorage.getItem('dessti:theme')
    var mode = stored === 'light' || stored === 'dark' || stored === 'system' || stored === 'auto' ? stored : 'auto'
    var dark
    if (mode === 'auto') {
      var schedule = { lightFrom: '07:00', darkFrom: '19:00' }
      try {
        var saved = JSON.parse(localStorage.getItem('dessti:theme-schedule') || 'null')
        if (saved && valid(saved.lightFrom) && valid(saved.darkFrom)) schedule = saved
      } catch (e) { }
      var now = new Date()
      var current = now.getHours() * 60 + now.getMinutes()
      var light = minutes(schedule.lightFrom)
      var night = minutes(schedule.darkFrom)
      var inLight = light === night ? true : light < night ? current >= light && current < night : current >= light || current < night
      dark = !inLight
    } else {
      dark = mode === 'dark' || (mode === 'system' && window.matchMedia('(prefers-color-scheme: dark)').matches)
    }
    document.documentElement.dataset.theme = dark ? 'dark' : 'light'
  } catch (e) {
    document.documentElement.dataset.theme = 'light'
  }
})()

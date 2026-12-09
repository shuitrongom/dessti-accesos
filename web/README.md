# Dessti Accesos · Web

Interfaz web con React 19, TypeScript, Vite 8, Tailwind CSS 4, React Router 8 y TanStack Query.

## Desarrollo

Requiere Node 22.12 o superior y la API corriendo en `http://localhost:5295`.

```
npm install
npm run dev
```

Abre `http://localhost:5173`. Vite reenvía `/api` a la API, así que navegador y API comparten origen y la cookie del refresh token funciona sin CORS. Para apuntar a otra API: `VITE_API_TARGET=http://host:puerto npm run dev`.

## Scripts

- `npm run typecheck`: verificación de tipos
- `npm test`: pruebas unitarias (Vitest)
- `npm run build`: build de producción en `dist/`

> En Windows, ejecuta los comandos desde una ruta con la letra de unidad en **mayúscula** (`C:\...`). Con `c:\` en minúscula, Vitest carga un módulo dos veces y falla con `Cannot read properties of undefined (reading 'config')`.

## Seguridad

- El access token vive solo en memoria y nunca se guarda en `localStorage`. La sesión se restaura con el refresh token, que viaja en una cookie HttpOnly.
- La exportación CSV neutraliza celdas que empiezan con `=`, `+`, `-` o `@` para evitar inyección de fórmulas en Excel.
- Ocultar menús según el rol es solo ergonomía. La autorización real la aplica la API.

## Despliegue en IIS (pendiente de validar)

El plan es publicar `dist/` en el mismo sitio que la API (mismo origen) con una regla de reescritura que mande al `index.html` las rutas que no sean `/api`. Falta definir y probar esa configuración.

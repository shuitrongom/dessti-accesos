import { defineConfig } from 'vitest/config'

// Configuración mínima: las pruebas actuales son de lógica pura y no necesitan los plugins de React ni Tailwind.
export default defineConfig({
  test: {
    environment: 'node',
    include: ['src/**/*.test.ts'],
  },
})

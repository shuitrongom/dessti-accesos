import { Navigate, Outlet, useLocation } from 'react-router'
import type { Role } from '../api/types'
import { Spinner } from '../components/ui'
import { useAuth } from './AuthContext'

/** Exige sesión iniciada. Mientras se restaura la sesión muestra un indicador de carga. */
export function RequireAuth() {
  const { status } = useAuth()
  const location = useLocation()

  if (status === 'loading') {
    return (
      <div className="grid min-h-dvh place-items-center">
        <Spinner label="Verificando sesión" />
      </div>
    )
  }
  if (status === 'anonymous') {
    return <Navigate to="/login" replace state={{ from: location.pathname }} />
  }
  return <Outlet />
}

/**
 * Restringe una ruta por rol. Es solo ergonomía de la interfaz: la autorización real
 * la aplica siempre la API.
 */
export function RequireRole({ roles }: { roles: Role[] }) {
  const { hasRole } = useAuth()
  // Sin permiso se vuelve al inicio de la persona en lugar de mostrar un error:
  // así un enlace guardado de otro rol (o de una sesión anterior) nunca deja la pantalla vacía.
  if (!hasRole(...roles)) return <Navigate to="/" replace />
  return <Outlet />
}

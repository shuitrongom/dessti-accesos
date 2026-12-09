import { Component, type ErrorInfo, type ReactNode } from 'react'

interface Props {
  children: ReactNode
  /** Cambia al navegar: así la pantalla se recupera sola al ir a otra sección. */
  resetKey?: string
}

interface State {
  error: Error | null
}

/**
 * Evita la pantalla en blanco: si algo falla al dibujar, se muestra un aviso con la opción de reintentar
 * y el resto de la aplicación (menú, sesión) sigue disponible.
 */
export class ErrorBoundary extends Component<Props, State> {
  state: State = { error: null }

  static getDerivedStateFromError(error: Error): State {
    return { error }
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('Error al dibujar la pantalla:', error, info.componentStack)
  }

  componentDidUpdate(previous: Props) {
    if (this.state.error && previous.resetKey !== this.props.resetKey) {
      this.setState({ error: null })
    }
  }

  render() {
    if (!this.state.error) return this.props.children
    return (
      <div role="alert" className="mx-auto mt-10 max-w-lg rounded-3xl bg-white p-8 text-center shadow-lift ring-1 ring-slate-900/10">
        <h2 className="text-lg font-semibold text-brand-900">Algo salió mal en esta pantalla</h2>
        <p className="mt-2 text-sm text-slate-600">
          El resto de la aplicación sigue funcionando. Intenta de nuevo; si se repite, avisa al administrador con la hora en que ocurrió.
        </p>
        <p className="mt-3 break-words rounded-xl bg-slate-50 px-3 py-2 font-mono text-xs text-slate-500">{this.state.error.message}</p>
        <button
          type="button"
          onClick={() => this.setState({ error: null })}
          className="mt-5 rounded-xl bg-brand-900 px-4 py-2 text-sm font-semibold text-white hover:opacity-90"
        >
          Reintentar
        </button>
      </div>
    )
  }
}

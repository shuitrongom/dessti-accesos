import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { DESSTI_LOGO } from '../lib/branding'

/* Datos de contacto del aviso: se editan aquí y se reflejan en toda la página. */
const CONTACT_EMAIL = 'servidessti@dess-ti.com'
const CONTACT_PLACE = 'Toluca, Estado de México, México'
const LAST_UPDATE = '11 de diciembre de 2026'
const VERSION = '1.2'

const sections = [
  ['quienes', '1. Quiénes somos y cuál es nuestro papel'],
  ['datos', '2. Qué datos tratamos'],
  ['permisos', '3. Permisos del teléfono'],
  ['finalidades', '4. Para qué usamos tus datos'],
  ['terceros', '5. Con quién se comparten'],
  ['conservacion', '6. Cuánto tiempo se conservan'],
  ['seguridad', '7. Cómo los protegemos'],
  ['derechos', '8. Tus derechos y cómo ejercerlos'],
  ['eliminar', '9. Eliminación de cuenta y datos'],
  ['menores', '10. Menores de edad'],
  ['cookies', '11. Cookies y almacenamiento local'],
  ['cambios', '12. Cambios a este aviso'],
  ['autoridad', '13. Contacto y autoridad'],
] as const

function Section({ id, title, children }: { id: string; title: string; children: ReactNode }) {
  return (
    <section id={id} className="scroll-mt-24 space-y-3 border-t border-slate-200 pt-8">
      <h2 className="text-xl font-bold tracking-tight text-slate-900">{title}</h2>
      {children}
    </section>
  )
}

const P = ({ children }: { children: ReactNode }) => <p className="leading-7 text-slate-700">{children}</p>

function List({ items }: { items: ReactNode[] }) {
  return (
    <ul className="list-disc space-y-1.5 pl-6 leading-7 text-slate-700 marker:text-slate-400">
      {items.map((item, index) => (
        <li key={index}>{item}</li>
      ))}
    </ul>
  )
}

function Table({ head, rows }: { head: string[]; rows: ReactNode[][] }) {
  return (
    <div className="overflow-x-auto rounded-xl ring-1 ring-slate-200">
      <table className="w-full min-w-[34rem] border-collapse text-left text-sm">
        <thead className="bg-slate-100 text-slate-700">
          <tr>
            {head.map((h) => (
              <th key={h} className="px-4 py-2.5 font-semibold">
                {h}
              </th>
            ))}
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-200 text-slate-700">
          {rows.map((row, index) => (
            <tr key={index} className="align-top">
              {row.map((cell, i) => (
                <td key={i} className={i === 0 ? 'px-4 py-3 font-medium text-slate-900' : 'px-4 py-3'}>
                  {cell}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

/** Aviso de privacidad público (sin sesión): lo exigen la App Store, Google Play y la ley mexicana. */
export function PrivacyPage() {
  return (
    <div className="min-h-dvh bg-white text-slate-800">
      <header className="border-b border-slate-200 bg-slate-50">
        <div className="mx-auto flex max-w-3xl items-center justify-between gap-4 px-5 py-4">
          <div className="flex items-center gap-3">
            <img src={DESSTI_LOGO} alt="" className="size-10 rounded-xl bg-white object-cover ring-1 ring-slate-200" />
            <div>
              <p className="font-bold leading-tight text-slate-900">
                Dessti<span className="text-sky-600">Accesos</span>
              </p>
              <p className="text-xs text-slate-500">por Dess-TI · Soluciones tecnológicas a la medida</p>
            </div>
          </div>
          <Link to="/login" className="text-sm font-medium text-sky-700 hover:underline">
            Ir al inicio de sesión
          </Link>
        </div>
      </header>

      <main className="mx-auto max-w-3xl space-y-8 px-5 py-10">
        <div className="space-y-3">
          <p className="text-xs font-semibold uppercase tracking-[0.2em] text-sky-700">Aviso de privacidad</p>
          <h1 className="text-3xl font-extrabold tracking-tight text-slate-900">Aviso de privacidad y política de privacidad de Dess-TI Accesos</h1>
          <p className="text-sm text-slate-500">
            Versión {VERSION} · Última actualización: {LAST_UPDATE}
          </p>
          <P>
            Este aviso explica qué datos personales se tratan cuando usas <strong>Dess-TI Accesos</strong> (la aplicación móvil para iPhone y Android y el
            sitio web), para qué se usan, con quién se comparten y cómo puedes ejercer tus derechos. Se emite conforme a la Ley Federal de Protección de Datos
            Personales en Posesión de los Particulares (LFPDPPP) y demás disposiciones aplicables en México.
          </P>
        </div>

        <nav aria-label="Contenido" className="rounded-2xl bg-slate-50 p-5 ring-1 ring-slate-200">
          <p className="mb-2 text-sm font-semibold text-slate-900">Contenido</p>
          <ul className="grid gap-1 text-sm sm:grid-cols-2">
            {sections.map(([id, title]) => (
              <li key={id}>
                <a href={`#${id}`} className="text-sky-700 hover:underline">
                  {title}
                </a>
              </li>
            ))}
          </ul>
        </nav>

        <Section id="quienes" title={sections[0][1]}>
          <P>
            <strong>Dess-TI</strong> (“Dess-TI”, “nosotros”), con domicilio en {CONTACT_PLACE}, desarrolla y opera Dess-TI Accesos, un sistema de control de
            asistencia y accesos que las empresas contratan para sus equipos de trabajo.
          </P>
          <P>Conviene distinguir dos papeles:</P>
          <List
            items={[
              <>
                <strong>La empresa que te emplea (tu patrón) es la responsable</strong> de tus datos de asistencia: decide qué se registra, cuándo y para qué
                fines laborales, y los usa para administrar tu relación de trabajo (horarios, puntualidad, incidencias, nómina y cumplimiento de la Ley
                Federal del Trabajo).
              </>,
              <>
                <strong>Dess-TI actúa como encargado</strong>: almacena y procesa esos datos por cuenta de la empresa, siguiendo sus instrucciones y bajo el
                contrato de servicio, y no los usa para fines propios.
              </>,
              <>
                Dess-TI es <strong>responsable</strong> únicamente de los datos que trata para operar el servicio por sí mismo: seguridad de la plataforma,
                soporte técnico y atención de solicitudes de privacidad.
              </>,
            ]}
          />
          <P>
            Si tienes dudas sobre qué hace tu empresa con tus datos, tu primer punto de contacto es su área de Recursos Humanos. También puedes escribirnos a{' '}
            <a className="text-sky-700 hover:underline" href={`mailto:${CONTACT_EMAIL}`}>
              {CONTACT_EMAIL}
            </a>
            .
          </P>
        </Section>

        <Section id="datos" title={sections[1][1]}>
          <P>Tratamos únicamente los datos necesarios para registrar y consultar la asistencia:</P>
          <Table
            head={['Categoría', 'Datos', 'Origen']}
            rows={[
              ['Identificación y cuenta', 'Nombre, correo electrónico, número de empleado, puesto, departamento, fecha de ingreso, rol (empleado, supervisor o administrador) y, de forma opcional, fecha de nacimiento y fotografía de perfil.', 'La captura la empresa; tú puedes actualizar tu contraseña.'],
              ['Registros de asistencia', 'Tipo de movimiento (entrada, salida a comer, regreso, salida), fecha y hora, origen (app, web o kiosco) y resultado (aceptado o rechazado, con el motivo).', 'Se generan cuando registras tu asistencia.'],
              ['Ubicación', 'Coordenadas del teléfono y precisión del GPS en el momento de registrar, y si estabas dentro o fuera de la zona de trabajo (con la distancia).', 'El teléfono, solo al registrar y con tu permiso.'],
              ['Equipo y conexión', 'Modelo y sistema del teléfono, versión de la app, un identificador de instalación de la app, dirección IP y agente de usuario.', 'Se obtienen automáticamente al usar el servicio.'],
              ['Incidencias', 'Solicitudes de permiso, vacaciones, incapacidad, justificantes, olvido de checada y tiempo extra: fechas, motivo escrito por ti, estatus y comentarios de quien las revisa.', 'Las capturas tú o tu supervisor.'],
              ['Selfie de verificación', 'Fotografía de tu rostro: una selfie de referencia (se renueva cada 90 días) y una selfie en cada registro de la app (entrada, salida a comer, regreso y salida), con el resultado de la prueba en vivo y, en su caso, la revisión de tu responsable.', 'La cámara frontal de tu teléfono, con tu consentimiento expreso.'],
              ['Notificaciones', 'Identificador del teléfono para enviar avisos (token de notificaciones push) y el tipo de teléfono (iPhone o Android).', 'La app, si aceptas recibir notificaciones.'],
              ['Expediente laboral (Recursos Humanos)', 'CURP, RFC, NSS, domicilio, contacto de emergencia, documentos del expediente (contrato, comprobantes, constancias) con su vigencia, historial de puestos y salario, capacitaciones (DC-3), baja y su causa, y confirmaciones de lectura de comunicados.', 'Los captura Recursos Humanos de tu empresa; algunos los entregas tú.'],
              ['Credencial para votar (INE)', 'Fotografía del frente y del reverso, nombre, CURP, clave de elector, CIC, vigencia y el resultado de la validación.', 'La cámara trasera de tu teléfono o la captura de RH, con tu consentimiento expreso.'],
              ['Cuestionarios NOM-035', 'Tus respuestas a las Guías de referencia I, II o III de la NOM-035-STPS-2018 y, en la Guía I, si requieres valoración clínica.', 'Las contestas tú cuando tu empresa abre un cuestionario.'],
              ['Seguridad y auditoría', 'Inicios de sesión, cambios de contraseña, verificación en dos pasos, bitácora de acciones de administración y firmas de integridad de los registros.', 'Se generan al operar el sistema.'],
            ]}
          />
          <P>
            <strong>Datos que no recabamos:</strong> no accedemos a tus contactos, galería de fotos, micrófono, mensajes ni archivos del teléfono; la cámara
            frontal se usa únicamente para tu selfie de verificación y la trasera solo para fotografiar tu INE cuando tú lo decides. No rastreamos tu ubicación fuera del momento de registrar. No vendemos tus datos ni los usamos para publicidad, y la app no incluye herramientas de publicidad ni de
            análisis de terceros.
          </P>
          <P>
            <strong>Credencial para votar (INE).</strong> Se usa para integrar tu expediente y evitar la suplantación de identidad. La app lee el texto de la
            credencial <strong>en tu teléfono</strong> y el servidor revisa que los datos sean coherentes (formato y dígito verificador de la CURP, clave de
            elector, dígitos de control del reverso, vigencia, coincidencia con tu nombre y que la credencial no esté registrada a otra persona). No se consulta
            al INE ni a ningún tercero. Solo la ve Recursos Humanos de tu empresa, se guarda mientras dure tu relación laboral y se elimina junto con tu
            expediente.
          </P>
          <P>
            <strong>Cuestionarios NOM-035.</strong> Tu empresa está obligada a identificar factores de riesgo psicosocial y a trabajadores expuestos a
            acontecimientos traumáticos severos. Tus respuestas son <strong>confidenciales</strong>: los resultados se muestran de forma agregada. Solo en la
            Guía I, y únicamente para canalizarte a valoración clínica como lo indica la norma, Recursos Humanos sabe si la requieres, sin ver tus respuestas
            individuales. Los resultados se conservan por el plazo que marca la norma.
          </P>
          <P>
            <strong>Datos sensibles.</strong> Fuera de los cuestionarios NOM-035, el sistema no solicita datos de salud. Si adjuntas el motivo de una incapacidad, te pedimos escribir lo mínimo
            necesario y <strong>no incluir diagnósticos</strong>; los comprobantes médicos se entregan a tu empresa por sus canales habituales.
          </P>
          <P>
            <strong>Selfie de verificación (dato personal sensible).</strong> Para evitar que alguien más registre tu asistencia, la app te pide una selfie de
            referencia la primera vez que entras y cada 90 días, y una selfie en cada movimiento. La app analiza tu rostro <strong>en tu teléfono</strong> para
            comprobar que hay una persona real y de frente (por ejemplo, pidiéndote girar la cabeza o sonreír); ese análisis no sale del teléfono. Al servidor
            solo se envía la fotografía. Tu rostro se trata con tu <strong>consentimiento expreso</strong>, que das antes de tomar la primera selfie, y puedes
            revocarlo en cualquier momento (sección 8). Si lo revocas, la app no podrá registrar tu asistencia y tu empresa deberá ofrecerte otra forma de
            registro. Hoy no se crean plantillas biométricas ni se hace una comparación automática de rostros: las selfies las revisan personas autorizadas de
            tu empresa. Si algún día se activa una comparación automática, se te informará en una versión actualizada de este aviso y se pedirá de nuevo tu
            consentimiento.
          </P>
          <P>
            <strong>Face ID y huella.</strong> El desbloqueo opcional con Face ID, huella o reconocimiento facial del teléfono lo realiza el propio sistema
            operativo. Dess-TI Accesos solo recibe la respuesta “sí” o “no” y <strong>no recibe, copia ni almacena</strong> esos datos biométricos.
          </P>
        </Section>

        <Section id="permisos" title={sections[2][1]}>
          <Table
            head={['Permiso', 'Para qué se usa', 'Cómo controlarlo']}
            rows={[
              ['Ubicación (solo mientras usas la app)', 'Validar que registras tu asistencia en tu zona de trabajo y mostrarte la distancia y la calidad de la señal. La ubicación se envía al servidor únicamente cuando pulsas registrar; no hay seguimiento en segundo plano.', 'Ajustes del teléfono > Dess-TI Accesos > Ubicación. Sin este permiso no se puede registrar asistencia desde la app.'],
              ['Cámara (cámara frontal)', 'Tomar tu selfie de verificación al enrolarte y en cada registro. Se usa solo en esa pantalla; no se graba video ni se accede a tu galería.', 'Ajustes del teléfono > Dess-TI Accesos > Cámara. Sin este permiso no se puede registrar asistencia desde la app.'],
              ['Cámara trasera', 'Fotografiar el frente y el reverso de tu INE, solo cuando eliges registrarla en Perfil > Mi INE.', 'Ajustes del teléfono > Dess-TI Accesos > Cámara. Es opcional: RH puede capturarla.'],
              ['Notificaciones', 'Avisarte si aún no registras tu entrada, si tu solicitud fue aprobada o rechazada, si tienes una por revisar, y de comunicados y cuestionarios de Recursos Humanos.', 'Ajustes del teléfono > Notificaciones. Es opcional.'],
              ['Face ID / huella (opcional)', 'Pedir tu verificación para abrir la app. El sistema operativo la procesa; nosotros no la recibimos.', 'Perfil > Desbloqueo biométrico dentro de la app.'],
            ]}
          />
        </Section>

        <Section id="finalidades" title={sections[3][1]}>
          <P>Usamos los datos exclusivamente para estas finalidades, necesarias para el servicio y para la relación laboral:</P>
          <List
            items={[
              'Registrar y consultar tu asistencia: entradas, comidas, salidas, retardos, faltas y horas trabajadas.',
              'Validar que el registro se hizo desde la zona de trabajo autorizada (geocerca) y detectar intentos irregulares, como ubicación imprecisa o simulada.',
              'Verificar tu identidad con una selfie al registrar tu asistencia desde la app, para evitar que alguien más registre en tu lugar.',
              'Tramitar tus solicitudes de permisos, vacaciones, incapacidades y correcciones.',
              'Integrar y mantener tu expediente laboral, validar tu credencial para votar y registrar tus capacitaciones y comunicados leídos.',
              'Aplicar los cuestionarios de la NOM-035-STPS-2018 y cumplir las obligaciones que esa norma impone a tu empresa.',
              'Calcular indicadores y reportes de asistencia y de cumplimiento de la Ley Federal del Trabajo para tu empresa.',
              'Enviarte avisos operativos por correo y por notificaciones push, como recordatorios de entrada y resultados de solicitudes.',
              'Mantener la seguridad de la plataforma, prevenir fraudes y suplantación, y conservar la bitácora de auditoría.',
              'Brindar soporte técnico y atender solicitudes de privacidad.',
            ]}
          />
          <P>No existen finalidades secundarias: no hacemos mercadotecnia, perfiles comerciales ni venta o cesión de datos con fines distintos a los anteriores.</P>
        </Section>

        <Section id="terceros" title={sections[4][1]}>
          <P>
            Tus datos no se venden. Solo participan proveedores que hacen posible el servicio, bajo el principio de mínimo necesario. Tu empresa y las personas que ella
            autoriza (administradores y supervisores) ven los datos de asistencia de su equipo; cada empresa solo accede a su propia información. Las selfies no
            se comparten con ningún tercero: se guardan en los servidores de Dess-TI y las ve únicamente el personal autorizado de tu empresa.
          </P>
          <Table
            head={['Proveedor', 'Qué recibe', 'Para qué']}
            rows={[
              ['Google (Firebase Cloud Messaging)', 'Identificador del teléfono Android y el texto de la notificación.', 'Entregar notificaciones push en Android.'],
              ['Apple (Apple Push Notification service)', 'Identificador del teléfono iPhone y el texto de la notificación.', 'Entregar notificaciones push en iPhone.'],
              ['Google Workspace (correo)', 'Tu correo y el contenido del aviso.', 'Enviar correos de acceso, restablecimiento de contraseña y avisos.'],
              ['OpenStreetMap / Photon (solo administradores en la web)', 'Texto de la dirección o coordenadas de la sede que se busca, y tu dirección IP.', 'Buscar direcciones y mostrar mapas al configurar sedes y revisar ubicaciones.'],
              ['Expo / Apple / Google (tiendas)', 'Datos técnicos de instalación que cada tienda gestiona por sí misma.', 'Distribuir y actualizar la aplicación.'],
            ]}
          />
          <P>
            Algunos de estos proveedores procesan datos fuera de México. Estas <strong>remisiones y transferencias</strong> son necesarias para prestar el
            servicio que solicitas y para la relación laboral, por lo que no requieren un consentimiento adicional conforme a la ley. También podremos
            compartir información cuando una autoridad competente lo requiera por mandato legal.
          </P>
        </Section>

        <Section id="conservacion" title={sections[5][1]}>
          <List
            items={[
              'Los registros de asistencia se conservan mientras dure la relación laboral y por el plazo que exijan las leyes laborales y fiscales aplicables; por ejemplo, el artículo 804 de la Ley Federal del Trabajo obliga al patrón a conservar los controles de asistencia durante la relación de trabajo y un año después.',
              'Cuando una empresa termina su contrato con Dess-TI, sus datos se conservan un periodo de gracia no mayor a 90 días para que pueda exportarlos y después se eliminan o se anonimizan, salvo que una ley exija conservarlos.',
              'Las selfies de cada registro se eliminan automáticamente a los 90 días. La selfie de referencia dura 90 días: al vencer se te pide una nueva, que reemplaza a la anterior. Si se eliminan o anonimizan tus datos (sección 9), también se eliminan tus selfies.',
              'El expediente laboral, incluida la INE, se conserva mientras dure la relación laboral y el plazo legal posterior; después se elimina.',
              'Los resultados de los cuestionarios NOM-035 se conservan el plazo que exige la propia norma para acreditar su cumplimiento.',
              'Los respaldos de seguridad se renuevan periódicamente y se eliminan a los 30 días.',
              'Los tokens de notificaciones se borran al cerrar sesión en la app, al reinstalarla o cuando el proveedor indica que ya no son válidos.',
            ]}
          />
        </Section>

        <Section id="seguridad" title={sections[6][1]}>
          <P>Aplicamos medidas administrativas, técnicas y físicas para proteger tus datos, entre ellas:</P>
          <List
            items={[
              'Conexión cifrada (HTTPS/TLS) entre la app, el sitio web y el servidor.',
              'Aislamiento de datos por empresa a nivel de base de datos (seguridad por filas), de modo que una empresa no puede ver la información de otra.',
              'Contraseñas almacenadas con función de resumen (hash), bloqueo temporal tras intentos fallidos y verificación en dos pasos opcional.',
              'La sesión de la app se guarda en el almacén seguro del teléfono (Keychain en iPhone, Keystore en Android) y puede protegerse con biometría.',
              'Registros de asistencia con firma de integridad y sellos encadenados, que permiten detectar alteraciones.',
              'Las selfies solo se descargan con una sesión autorizada, dentro del alcance de cada responsable, y se entregan sin guardarse en caché.',
              'Bitácora de auditoría de las acciones de administración y control de acceso por roles.',
              'Respaldos periódicos y acceso restringido a los servidores y a las credenciales.',
            ]}
          />
          <P>
            Ningún sistema es infalible. Si ocurre una vulneración que afecte de forma significativa tus derechos, te lo informaremos, a ti y a tu empresa, en
            cuanto lo confirmemos, junto con las medidas que puedes tomar.
          </P>
        </Section>

        <Section id="derechos" title={sections[7][1]}>
          <P>
            Tienes derecho a <strong>Acceder</strong> a tus datos y conocer cómo se usan, a <strong>Rectificarlos</strong> si son inexactos, a pedir su{' '}
            <strong>Cancelación</strong> cuando proceda y a <strong>Oponerte</strong> a su uso para fines específicos (derechos ARCO). También puedes revocar los
            consentimientos que hayas dado y limitar el uso o la divulgación de tus datos.
          </P>
          <P>Para ejercerlos:</P>
          <List
            items={[
              <>
                Escribe a{' '}
                <a className="text-sky-700 hover:underline" href={`mailto:${CONTACT_EMAIL}?subject=Solicitud%20de%20privacidad`}>
                  {CONTACT_EMAIL}
                </a>{' '}
                con el asunto “Solicitud de privacidad”.
              </>,
              'Indica tu nombre completo, el correo de tu cuenta, la empresa en la que trabajas y qué derecho quieres ejercer, con una descripción clara de tu petición. Para proteger tu información podremos pedirte que acredites tu identidad.',
              'Como tus datos de asistencia pertenecen al expediente laboral que administra tu empresa, la solicitud puede requerir su intervención. Si ella es la responsable, te lo indicaremos y le daremos curso.',
              'Responderemos dentro de los plazos de la ley (hasta 20 días hábiles para comunicarte la determinación) y, si procede, haremos efectiva la solicitud en los plazos legales siguientes.',
            ]}
          />
          <P>Algunos datos no pueden eliminarse mientras exista una obligación legal de conservarlos, por ejemplo los controles de asistencia de una relación laboral vigente.</P>
        </Section>

        <Section id="eliminar" title={sections[8][1]}>
          <P>
            Las cuentas de Dess-TI Accesos las crea y administra tu empresa; la aplicación no permite registrarse por cuenta propia. Para solicitar que se elimine
            tu cuenta y los datos asociados:
          </P>
          <List
            items={[
              <>
                Envía un correo a{' '}
                <a className="text-sky-700 hover:underline" href={`mailto:${CONTACT_EMAIL}?subject=Eliminar%20mi%20cuenta`}>
                  {CONTACT_EMAIL}
                </a>{' '}
                con el asunto “Eliminar mi cuenta”, desde el correo de tu cuenta o acreditando tu identidad.
              </>,
              'Procesaremos la solicitud con la empresa responsable. Si ya no trabajas ahí, se dará de baja tu acceso y se eliminarán o anonimizarán tus datos, salvo los que la ley obligue a conservar.',
              'Para dejar de recibir notificaciones basta con cerrar sesión en la app, o desactivar las notificaciones en los ajustes del teléfono.',
              'Si desinstalas la app, los datos del teléfono se borran; los registros de asistencia ya generados permanecen en el servidor conforme a la sección de conservación.',
            ]}
          />
        </Section>

        <Section id="menores" title={sections[9][1]}>
          <P>
            El servicio está dirigido a personas en edad legal de trabajar y no a menores de 15 años. Cuando una empresa registra a trabajadores adolescentes
            conforme a la ley, es ella quien debe contar con las autorizaciones que la legislación laboral exige. Si crees que se registraron datos de un menor sin
            que corresponda, escríbenos para revisarlo.
          </P>
        </Section>

        <Section id="cookies" title={sections[10][1]}>
          <P>
            El sitio web utiliza únicamente lo indispensable para funcionar: una cookie de sesión segura (HttpOnly) para mantener tu sesión iniciada y el
            almacenamiento local del navegador para recordar tus preferencias, como el tema claro u oscuro. No usamos cookies publicitarias ni de seguimiento de
            terceros.
          </P>
        </Section>

        <Section id="cambios" title={sections[11][1]}>
          <P>
            Podemos actualizar este aviso por cambios legales, técnicos o del servicio. La versión vigente siempre estará en esta dirección con su fecha de
            actualización. Si el cambio afecta de manera importante el tratamiento de tus datos, te lo haremos saber por la app, por correo o por medio de tu
            empresa.
          </P>
        </Section>

        <Section id="autoridad" title={sections[12][1]}>
          <P>
            <strong>Contacto de privacidad:</strong>{' '}
            <a className="text-sky-700 hover:underline" href={`mailto:${CONTACT_EMAIL}`}>
              {CONTACT_EMAIL}
            </a>{' '}
            · {CONTACT_PLACE}.
          </P>
          <P>
            Si consideras que tu derecho a la protección de datos personales ha sido vulnerado, puedes acudir ante la autoridad en la materia: la Secretaría
            Anticorrupción y Buen Gobierno, o la que la ley designe en su momento.
          </P>
        </Section>

        <footer className="border-t border-slate-200 pt-6 text-center text-xs text-slate-500">
          © {new Date().getFullYear()} Dess-TI · Soluciones tecnológicas a la medida
        </footer>
      </main>
    </div>
  )
}

import { Ionicons } from '@expo/vector-icons'
import { useQuery } from '@tanstack/react-query'
import { Redirect, Tabs } from 'expo-router'
import { ActivityIndicator, View, type ColorValue } from 'react-native'
import { faceStatusKey, getFaceStatus } from '../../src/api/face'
import { colors } from '../../src/ui/theme'

type IconName = React.ComponentProps<typeof Ionicons>['name']

const tab = (title: string, active: IconName, idle: IconName) => ({
  title,
  tabBarIcon: ({ focused, color }: { focused: boolean; color: ColorValue }) => <Ionicons name={focused ? active : idle} size={23} color={color as string} />,
})

export default function AppTabs() {
  // Sin selfie de verificación vigente no se entra a la app: primero se enrola (primera vez o cada 90 días).
  const face = useQuery({ queryKey: faceStatusKey, queryFn: getFaceStatus, retry: 1 })
  if (face.isLoading) {
    return (
      <View style={{ flex: 1, backgroundColor: colors.bg, alignItems: 'center', justifyContent: 'center' }}>
        <ActivityIndicator color="#fff" />
      </View>
    )
  }
  if (face.data?.needsEnrollment) return <Redirect href="/enroll" />

  return (
    <Tabs
      screenOptions={{
        headerShown: false,
        tabBarActiveTintColor: colors.accent,
        tabBarInactiveTintColor: colors.faint,
        tabBarStyle: { backgroundColor: '#060E2E', borderTopColor: 'rgba(255,255,255,0.1)', height: 84, paddingTop: 6 },
        tabBarLabelStyle: { fontSize: 11, fontWeight: '700' },
        sceneStyle: { backgroundColor: colors.bg },
      }}
    >
      <Tabs.Screen name="index" options={tab('Registro', 'finger-print', 'finger-print-outline')} />
      <Tabs.Screen name="access" options={tab('Accesos', 'time', 'time-outline')} />
      <Tabs.Screen name="history" options={tab('Asistencia', 'calendar', 'calendar-outline')} />
      <Tabs.Screen name="incidences" options={tab('Incidencias', 'document-text', 'document-text-outline')} />
      <Tabs.Screen name="profile" options={tab('Perfil', 'person-circle', 'person-circle-outline')} />
    </Tabs>
  )
}

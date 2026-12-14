# AWS Free Tier Setup — Guía paso a paso

> **Objetivo**: Levantar infraestructura gratis (12 meses) para el modo SaaS del ecommerce.
> **Costo estimado después del free tier**: ~$25-35/mes (EC2 + RDS + Secrets + Logs).

---

## 1. Prerrequisitos

- Cuenta AWS con facturación habilitada
- AWS CLI v2 instalado y configurado (`aws configure`)
- Dominio propio (opcional, si no usarás subdominio Vercel)
- GitHub repo con secrets configurados (ver sección **Secrets requeridos**)

---

## 2. VPC y Networking

### 2.1 VPC dedicada (aislamiento)

```bash
# Crear VPC (CIDR /16 = 65k IPs, suficiente)
aws ec2 create-vpc \
  --cidr-block 10.0.0.0/16 \
  --tag-specifications 'ResourceType=vpc,Tags=[{Key=Name,Value=enlatado-vpc}]'

# Guardar VPC_ID para siguiente pasos
VPC_ID=$(aws ec2 describe-vpcs --filters Name=tag:Name,Values=enlatado-vpc --query 'Vpcs[0].VpcId' --output text)
```

### 2.2 Subnets (2 AZs para alta disponibilidad básica)

```bash
# Subnet pública (AZ-a) - para NAT Gateway / ALB futuro
aws ec2 create-subnet \
  --vpc-id $VPC_ID \
  --cidr-block 10.0.1.0/24 \
  --availability-zone us-east-1a \
  --tag-specifications 'ResourceType=subnet,Tags=[{Key=Name,Value=enlatado-public-a}]'

# Subnet privada (AZ-a) - para EC2 + RDS
aws ec2 create-subnet \
  --vpc-id $VPC_ID \
  --cidr-block 10.0.11.0/24 \
  --availability-zone us-east-1a \
  --tag-specifications 'ResourceType=subnet,Tags=[{Key=Name,Value=enlatado-private-a}]'

# Subnet privada (AZ-b) - RDS Multi-AZ (si activas)
aws ec2 create-subnet \
  --vpc-id $VPC_ID \
  --cidr-block 10.0.12.0/24 \
  --availability-zone us-east-1b \
  --tag-specifications 'ResourceType=subnet,Tags=[{Key=Name,Value=enlatado-private-b}]'
```

### 2.3 Internet Gateway + NAT Gateway (para salida a internet desde subnets privadas)

```bash
# Internet Gateway
IGW_ID=$(aws ec2 create-internet-gateway \
  --tag-specifications 'ResourceType=internet-gateway,Tags=[{Key=Name,Value=enlatado-igw}]' \
  --query 'InternetGateway.InternetGatewayId' --output text)
aws ec2 attach-internet-gateway --internet-gateway-id $IGW_ID --vpc-id $VPC_ID

# Elastic IP para NAT Gateway
EIP_ALLOC=$(aws ec2 allocate-address --domain vpc --query 'AllocationId' --output text)

# NAT Gateway en subnet pública
NAT_ID=$(aws ec2 create-nat-gateway \
  --subnet-id $(aws ec2 describe-subnets --filters Name=tag:Name,Values=enlatado-public-a --query 'Subnets[0].SubnetId' --output text) \
  --allocation-id $EIP_ALLOC \
  --tag-specifications 'ResourceType=natgateway,Tags=[{Key=Name,Value=enlatado-nat}]' \
  --query 'NatGateway.NatGatewayId' --output text)

# Esperar a que NAT esté disponible
aws ec2 wait nat-gateway-available --nat-gateway-ids $NAT_ID
```

### 2.4 Route Tables

```bash
# Route table pública (IGW)
PUB_RT=$(aws ec2 create-route-table --vpc-id $VPC_ID --query 'RouteTable.RouteTableId' --output text)
aws ec2 create-route --route-table-id $PUB_RT --destination-cidr-block 0.0.0.0/0 --gateway-id $IGW_ID
aws ec2 associate-route-table --route-table-id $PUB_RT --subnet-id $(aws ec2 describe-subnets --filters Name=tag:Name,Values=enlatado-public-a --query 'Subnets[0].SubnetId' --output text)

# Route table privada (NAT)
PRIV_RT=$(aws ec2 create-route-table --vpc-id $VPC_ID --query 'RouteTable.RouteTableId' --output text)
aws ec2 create-route --route-table-id $PRIV_RT --destination-cidr-block 0.0.0.0/0 --nat-gateway-id $NAT_ID
aws ec2 associate-route-table --route-table-id $PRIV_RT --subnet-id $(aws ec2 describe-subnets --filters Name=tag:Name,Values=enlatado-private-a --query 'Subnets[0].SubnetId' --output text)
aws ec2 associate-route-table --route-table-id $PRIV_RT --subnet-id $(aws ec2 describe-subnets --filters Name=tag:Name,Values=enlatado-private-b --query 'Subnets[0].SubnetId' --output text)
```

---

## 3. Security Groups

### 3.1 SG para RDS (PostgreSQL) — Solo acceso desde SG de EC2

```bash
RDS_SG=$(aws ec2 create-security-group \
  --group-name enlatado-rds-sg \
  --description "PostgreSQL access from EC2 only" \
  --vpc-id $VPC_ID \
  --query 'GroupId' --output text)

# Regla: Puerto 5432 solo desde SG de la EC2 (crear después)
# aws ec2 authorize-security-group-ingress --group-id $RDS_SG --protocol tcp --port 5432 --source-group $EC2_SG
```

### 3.2 SG para EC2 (API) — SSH solo tu IP, HTTP/HTTPS desde Caddy/ALB

```bash
EC2_SG=$(aws ec2 create-security-group \
  --group-name enlatado-ec2-sg \
  --description "API server: SSH (my IP), 80/443 from Caddy/ALB" \
  --vpc-id $VPC_ID \
  --query 'GroupId' --output text)

# SSH solo TU IP pública (cambia 203.0.113.0/32 por tu IP real)
MY_IP=$(curl -s https://checkip.amazonaws.com)
aws ec2 authorize-security-group-ingress --group-id $EC2_SG --protocol tcp --port 22 --cidr ${MY_IP}/32

# HTTP/HTTPS desde cualquier lado (Caddy terminará TLS)
aws ec2 authorize-security-group-ingress --group-id $EC2_SG --protocol tcp --port 80 --cidr 0.0.0.0/0
aws ec2 authorize-security-group-ingress --group-id $EC2_SG --protocol tcp --port 443 --cidr 0.0.0.0/0

# Ahora permitir RDS SG desde EC2 SG
aws ec2 authorize-security-group-ingress --group-id $RDS_SG --protocol tcp --port 5432 --source-group $EC2_SG
```

---

## 4. RDS PostgreSQL 16 (Free Tier: db.t3.micro, 20GB)

### 4.1 Subnet Group para RDS (requiere 2+ subnets en AZs distintas)

```bash
PRIV_A=$(aws ec2 describe-subnets --filters Name=tag:Name,Values=enlatado-private-a --query 'Subnets[0].SubnetId' --output text)
PRIV_B=$(aws ec2 describe-subnets --filters Name=tag:Name,Values=enlatado-private-b --query 'Subnets[0].SubnetId' --output text)

aws rds create-db-subnet-group \
  --db-subnet-group-name enlatado-db-subnet-group \
  --db-subnet-group-description "Subnets for enlatado RDS" \
  --subnet-ids $PRIV_A $PRIV_B
```

### 4.2 Parameter Group (configuración PostgreSQL hardening)

```bash
aws rds create-db-parameter-group \
  --db-parameter-group-name enlatado-pg16-params \
  --db-parameter-group-family postgres16 \
  --description "Hardened PostgreSQL 16 for enlatado"

# Parámetros de seguridad y auditoría
aws rds modify-db-parameter-group \
  --db-parameter-group-name enlatado-pg16-params \
  --parameters \
    "ParameterName=shared_preload_libraries,ParameterValue=pg_audit,ApplyMethod=pending-reboot" \
    "ParameterName=rds.force_ssl,ParameterValue=1,ApplyMethod=pending-reboot" \
    "ParameterName=log_statement,ParameterValue=all,ApplyMethod=immediate" \
    "ParameterName=log_min_duration_statement,ParameterValue=1000,ApplyMethod=immediate" \
    "ParameterName=password_encryption,ParameterValue=scram-sha-256,ApplyMethod=immediate"
```

### 4.3 Crear instancia RDS (Free Tier)

```bash
# Generar password seguro y guardar en Secrets Manager (ver sección 5)
DB_PASSWORD=$(openssl rand -base64 32)

aws rds create-db-instance \
  --db-instance-identifier enlatado-db \
  --db-instance-class db.t3.micro \
  --engine postgres \
  --engine-version 16.4 \
  --allocated-storage 20 \
  --storage-type gp2 \
  --db-name enlatado \
  --master-username enlatado \
  --master-user-password "$DB_PASSWORD" \
  --vpc-security-group-ids $RDS_SG \
  --db-subnet-group-name enlatado-db-subnet-group \
  --db-parameter-group-name enlatado-pg16-params \
  --backup-retention-period 7 \
  --preferred-backup-window "03:00-04:00" \
  --preferred-maintenance-window "sun:04:00-sun:05:00" \
  --deletion-protection \
  --storage-encrypted \
  --enable-performance-insights \
  --performance-insights-retention-period 7 \
  --tags Key=Project,Value=enlatado Key=Environment,Value=production
```

> ⚠️ **Nota**: `MultiAZ=false` en free tier. Para producción real, activar Multi-AZ (cuesta doble).

### 4.4 Esperar a que esté disponible y obtener endpoint

```bash
aws rds wait db-instance-available --db-instance-identifier enlatado-db

DB_ENDPOINT=$(aws rds describe-db-instances --db-instance-identifier enlatado-db --query 'DBInstances[0].Endpoint.Address' --output text)
echo "RDS Endpoint: $DB_ENDPOINT"
```

---

## 5. Secrets Manager (Gratis: 10 secrets/mes, $0.40 c/u después)

Crear secrets para: DB password, JWT keys, AFIP cert, AFIP cert password.

```bash
# 1. DB Password (ya generado arriba)
aws secretsmanager create-secret \
  --name enlatado/prod/db-password \
  --description "PostgreSQL master password" \
  --secret-string "$DB_PASSWORD"

# 2. JWT Private Key (RSA 2048/4096 PEM) — generar local y subir
# openssl genrsa -out jwt_private.pem 4096
# openssl rsa -in jwt_private.pem -pubout -out jwt_public.pem
aws secretsmanager create-secret \
  --name enlatado/prod/jwt-private-key \
  --description "RSA private key for JWT signing (RS256)" \
  --secret-string file://jwt_private.pem

aws secretsmanager create-secret \
  --name enlatado/prod/jwt-public-key \
  --description "RSA public key for JWT validation" \
  --secret-string file://jwt_public.pem

# 3. AFIP Certificado (.pfx en base64) — solo si usás facturación
# cat afip_cert.pfx | base64 -w0 > afip_cert.b64
aws secretsmanager create-secret \
  --name enlatado/prod/afip-cert \
  --description "AFIP WSFEv1 certificate (PFX base64)" \
  --secret-string "$(cat afip_cert.b64)"

# 4. AFIP Cert Password
AFIP_CERT_PASS=$(openssl rand -base64 24)
aws secretsmanager create-secret \
  --name enlatado/prod/afip-cert-password \
  --description "AFIP certificate password" \
  --secret-string "$AFIP_CERT_PASS"
```

### 5.1 Rotación automática (Lambda, cada 90 días)

```bash
# Requiere crear Lambda function con código de rotación (ver docs/despliegue/secrets-rotation.md)
# aws secretsmanager rotate-secret --secret-id enlatado/prod/db-password --rotation-lambda-arn arn:aws:lambda:...
```

---

## 6. EC2 t3.micro (Free Tier: 750 hrs/mes)

### 6.1 User Data script (cloud-init) — Instala Docker, Caddy, CloudWatch Agent

Crear archivo `ec2-userdata.sh`:

```bash
#!/bin/bash
set -euo pipefail

# Actualizar e instalar dependencias
apt-get update -y
apt-get install -y docker.io docker-compose-plugin caddy awscli jq

# Habilitar Docker
systemctl enable --now docker
usermod -aG docker ubuntu

# Instalar CloudWatch Agent (para logs/métricas)
wget https://s3.amazonaws.com/amazoncloudwatch-agent/ubuntu/amd64/latest/amazon-cloudwatch-agent.deb
dpkg -i amazon-cloudwatch-agent.deb

# Configurar CloudWatch Agent (JSON en /opt/aws/amazon-cloudwatch-agent/bin/config.json)
cat > /opt/aws/amazon-cloudwatch-agent/bin/config.json <<'CWCONFIG'
{
  "logs": {
    "logs_collected": {
      "files": {
        "collect_list": [
          {
            "file_path": "/var/log/caddy/access.log",
            "log_group_name": "/aws/ec2/enlatado",
            "log_stream_name": "{instance_id}/caddy-access",
            "timestamp_format": "%Y-%m-%d %H:%M:%S"
          },
          {
            "file_path": "/home/ubuntu/enlatado/docker-compose.log",
            "log_group_name": "/aws/ec2/enlatado",
            "log_stream_name": "{instance_id}/docker-compose"
          }
        ]
      }
    }
  },
  "metrics": {
    "namespace": "Enlatado/EC2",
    "metrics_collected": {
      "cpu": {"measurement": ["cpu_usage_idle", "cpu_usage_user", "cpu_usage_system"], "metrics_collection_interval": 60},
      "mem": {"measurement": ["mem_used_percent"], "metrics_collection_interval": 60},
      "disk": {"measurement": ["disk_used_percent"], "metrics_collection_interval": 300, "resources": ["/"]},
      "net": {"measurement": ["bytes_sent", "bytes_recv"], "metrics_collection_interval": 60}
    }
  }
}
CWCONFIG

# Iniciar CloudWatch Agent
/opt/aws/amazon-cloudwatch-agent/bin/amazon-cloudwatch-agent-ctl \
  -a fetch-config -m ec2 -s -c file:/opt/aws/amazon-cloudwatch-agent/bin/config.json

# Crear directorio app y clonar repo (o descargar docker-compose.yml)
mkdir -p /home/ubuntu/enlatado
cd /home/ubuntu/enlatado

# Descargar docker-compose.yml desde repo (requiere token con read:packages)
# O copiarlo via SSM Parameter Store / S3
# aws s3 cp s3://tu-bucket/deploy/docker-compose.yml .

# Login a GHCR para pull de imágenes privadas
echo "${GITHUB_TOKEN}" | docker login ghcr.io -u "${GITHUB_ACTOR}" --password-stdin

# Pull y up
docker compose pull
docker compose up -d

# Log de resultado
docker compose ps > /home/ubuntu/enlatado/docker-compose.log 2>&1
```

### 6.2 Lanzar EC2 con IAM Role

```bash
# Crear IAM Role para EC2 (permisos mínimos)
cat > /tmp/ec2-trust-policy.json <<'EOF'
{
  "Version": "2012-10-17",
  "Statement": [{ "Effect": "Allow", "Principal": { "Service": "ec2.amazonaws.com" }, "Action": "sts:AssumeRole" }]
}
EOF

aws iam create-role --role-name enlatado-ec2-role --assume-role-policy-document file:///tmp/ec2-trust-policy.json

# Políticas inline (mínimo necesario)
cat > /tmp/ec2-permissions.json <<'EOF'
{
  "Version": "2012-10-17",
  "Statement": [
    { "Effect": "Allow", "Action": ["secretsmanager:GetSecretValue"], "Resource": "arn:aws:secretsmanager:*:*:secret:enlatado/prod/*" },
    { "Effect": "Allow", "Action": ["s3:GetObject", "s3:PutObject"], "Resource": "arn:aws:s3:::enlatado-pdfs-*/*" },
    { "Effect": "Allow", "Action": ["logs:CreateLogGroup", "logs:CreateLogStream", "logs:PutLogEvents"], "Resource": "arn:aws:logs:*:*:log-group:/aws/ec2/enlatado*" },
    { "Effect": "Allow", "Action": ["ecr:GetAuthorizationToken", "ecr:BatchGetImage", "ecr:GetDownloadUrlForLayer"], "Resource": "*" }
  ]
}
EOF

aws iam put-role-policy --role-name enlatado-ec2-role --policy-name EnlatadoEC2Perms --policy-document file:///tmp/ec2-permissions.json

# Instance Profile
aws iam create-instance-profile --instance-profile-name enlatado-ec2-profile
aws iam add-role-to-instance-profile --instance-profile-name enlatado-ec2-profile --role-name enlatado-ec2-role

# Esperar propagación
sleep 10

# Lanzar instancia (Ubuntu 22.04 AMI)
AMI_ID=$(aws ec2 describe-images --owners 099720109477 --filters Name=name,Values=ubuntu/images/hvm-ssd/ubuntu-jammy-22.04-amd64-server-* --query 'sort_by(Images, &CreationDate)[-1].ImageId' --output text)

INSTANCE_ID=$(aws ec2 run-instances \
  --image-id $AMI_ID \
  --instance-type t3.micro \
  --key-name TU_KEYPAIR_NAME \
  --security-group-ids $EC2_SG \
  --subnet-id $PRIV_A \
  --iam-instance-profile Name=enlatado-ec2-profile \
  --user-data file://ec2-userdata.sh \
  --tag-specifications 'ResourceType=instance,Tags=[{Key=Name,Value=enlatado-api}]' \
  --block-device-mappings '[{"DeviceName":"/dev/sda1","Ebs":{"VolumeSize":30,"VolumeType":"gp3","DeleteOnTermination":true}}]' \
  --query 'Instances[0].InstanceId' --output text)

echo "Instance ID: $INSTANCE_ID"
```

### 6.3 Asignar IP Elástica (para DNS estable)

```bash
EIP_ALLOC_EC2=$(aws ec2 allocate-address --domain vpc --query 'AllocationId' --output text)
aws ec2 associate-address --instance-id $INSTANCE_ID --allocation-id $EIP_ALLOC_EC2
ELASTIC_IP=$(aws ec2 describe-addresses --allocation-ids $EIP_ALLOC_EC2 --query 'Addresses[0].PublicIp' --output text)
echo "Elastic IP: $ELASTIC_IP"
```

---

## 7. DNS y TLS (Caddy en EC2)

### 7.1 Registros DNS (en tu proveedor: Route53, Cloudflare, GoDaddy, etc.)

```
A     @           <ELASTIC_IP>          ; api.enlatado.com.ar
A     api         <ELASTIC_IP>          ; api.enlatado.com.ar
CNAME www         enlatado.vercel.app   ; Frontend en Vercel
```

### 7.2 Caddyfile (ya incluido en docker-compose.yml volumen)

```caddyfile
# /home/ubuntu/enlatado/Caddyfile
api.enlatado.com.ar {
    reverse_proxy api:8080 {
        header_up Host {host}
        header_up X-Real-IP {remote}
        header_up X-Forwarded-For {remote}
        header_up X-Forwarded-Proto {scheme}
    }

    header {
        X-Frame-Options "DENY"
        X-Content-Type-Options "nosniff"
        Referrer-Policy "strict-origin-when-cross-origin"
        Permissions-Policy "geolocation=(), microphone=()"
        Strict-Transport-Security "max-age=31536000; includeSubDomains; preload"
    }

    # Rate limiting básico (100 req/10s por IP)
    @ratelimit {
        rate 100/10s
    }
    respond @ratelimit 429 "Too Many Requests"
}
```

Caddy obtiene certificados Let's Encrypt automáticamente al primer request.

---

## 8. S3 para PDFs y Backups (Free Tier: 5GB)

```bash
# Bucket para PDFs de facturas
aws s3api create-bucket --bucket enlatado-pdfs-$(aws sts get-caller-identity --query Account --output text) --region us-east-1

# Versioning + Lifecycle (90 días → Glacier)
aws s3api put-bucket-versioning --bucket enlatado-pdfs-... --versioning-configuration Status=Enabled

cat > /tmp/lifecycle.json <<'EOF'
{ "Rules": [{ "ID": "ArchiveOld", "Status": "Enabled", "Filter": {}, "Transitions": [{ "Days": 90, "StorageClass": "GLACIER" }] }] }
EOF
aws s3api put-bucket-lifecycle-configuration --bucket enlatado-pdfs-... --lifecycle-configuration file:///tmp/lifecycle.json
```

---

## 9. CloudWatch Dashboards y Alarms

### 9.1 Dashboard básico (JSON)

```bash
cat > /tmp/dashboard.json <<'EOF'
{
  "widgets": [
    { "type": "metric", "x": 0, "y": 0, "width": 12, "height": 6,
      "properties": { "metrics": [["Enlatado/EC2", "cpu_usage_idle", "InstanceId", "${INSTANCE_ID}"]], "title": "CPU Idle %", "view": "timeSeries" }},
    { "type": "metric", "x": 12, "y": 0, "width": 12, "height": 6,
      "properties": { "metrics": [["Enlatado/EC2", "mem_used_percent", "InstanceId", "${INSTANCE_ID}"]], "title": "Memory Used %", "view": "timeSeries" }},
    { "type": "metric", "x": 0, "y": 6, "width": 12, "height": 6,
      "properties": { "metrics": [["AWS/RDS", "CPUUtilization", "DBInstanceIdentifier", "enlatado-db"]], "title": "RDS CPU %", "view": "timeSeries" }},
    { "type": "metric", "x": 12, "y": 6, "width": 12, "height": 6,
      "properties": { "metrics": [["AWS/RDS", "DatabaseConnections", "DBInstanceIdentifier", "enlatado-db"]], "title": "RDS Connections", "view": "timeSeries" }},
    { "type": "metric", "x": 0, "y": 12, "width": 12, "height": 6,
      "properties": { "metrics": [["AWS/RDS", "FreeStorageSpace", "DBInstanceIdentifier", "enlatado-db"]], "title": "RDS Free Storage (Bytes)", "view": "timeSeries" }}
  ]
}
EOF

aws cloudwatch put-dashboard --dashboard-name Enlatado-Production --dashboard-body file:///tmp/dashboard.json
```

### 9.2 Alarms críticas

```bash
# CPU > 80% por 5 min
aws cloudwatch put-metric-alarm \
  --alarm-name Enlatado-EC2-HighCPU \
  --alarm-description "EC2 CPU > 80%" \
  --metric-name cpu_usage_idle --namespace Enlatado/EC2 \
  --dimensions Name=InstanceId,Value=$INSTANCE_ID \
  --statistic Average --period 300 --evaluation-periods 1 \
  --threshold 20 --comparison-operator LessThanThreshold \
  --alarm-actions arn:aws:sns:us-east-1:ACCOUNT:enlatado-alerts

# RAM > 85%
aws cloudwatch put-metric-alarm \
  --alarm-name Enlatado-EC2-HighMem \
  --alarm-description "EC2 Memory > 85%" \
  --metric-name mem_used_percent --namespace Enlatado/EC2 \
  --dimensions Name=InstanceId,Value=$INSTANCE_ID \
  --statistic Average --period 300 --evaluation-periods 1 \
  --threshold 85 --comparison-operator GreaterThanThreshold \
  --alarm-actions arn:aws:sns:us-east-1:ACCOUNT:enlatado-alerts

# RDS Storage < 2GB
aws cloudwatch put-metric-alarm \
  --alarm-name Enlatado-RDS-LowStorage \
  --alarm-description "RDS Free Storage < 2GB" \
  --metric-name FreeStorageSpace --namespace AWS/RDS \
  --dimensions Name=DBInstanceIdentifier,Value=enlatado-db \
  --statistic Average --period 300 --evaluation-periods 1 \
  --threshold 2147483648 --comparison-operator LessThanThreshold \
  --alarm-actions arn:aws:sns:us-east-1:ACCOUNT:enlatado-alerts
```

---

## 10. Secrets requeridos en GitHub (Settings → Secrets → Actions)

| Secret | Descripción | Obligatorio |
|--------|-------------|-------------|
| `AWS_STAGING_HOST` | IP/DNS EC2 staging | Solo si deploy staging |
| `AWS_PROD_HOST` | IP/DNS EC2 producción | Solo si deploy prod |
| `STAGING_API_URL` | URL health check staging | Solo si deploy staging |
| `PROD_API_URL` | URL health check prod | Solo si deploy prod |
| `VERCEL_TOKEN` | Token Vercel (Account Settings) | Para deploy frontend |
| `VERCEL_ORG_ID` | `vercel inspect` → orgId | Para deploy frontend |
| `VERCEL_PROJECT_ID` | `vercel inspect` → projectId | Para deploy frontend |
| `PRODUCTION_APPROVERS` | GitHub usernames (coma-separated) | Para approval gate |
| `SLACK_WEBHOOK_URL` | Webhook Slack para notificaciones | Opcional |
| `SONAR_TOKEN` | Token SonarCloud | Para code-quality job |
| `GITHUB_TOKEN` | Automático (no tocar) | Para GHCR push |

---

## 11. Verificación post-deploy

```bash
# 1. Health checks
curl -f https://api.enlatado.com.ar/health
curl -f https://api.enlatado.com.ar/health/ready

# 2. Verificar logs en CloudWatch
aws logs tail /aws/ec2/enlatado --follow

# 3. Test endpoints críticos
curl -X POST https://api.enlatado.com.ar/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"admin@test.com","password":"Test1234"}'

# 4. Verificar RDS conectividad desde EC2
docker exec enlatado-api wget -qO- http://localhost:8080/health/ready
```

---

## 12. Costos estimados (post Free Tier)

| Recurso | Config | Costo/mes (US-East-1) |
|---------|--------|----------------------|
| EC2 t3.micro | On-demand, 24/7 | ~$8.50 |
| RDS db.t3.micro | Single-AZ, 20GB gp2 | ~$15.00 |
| Secrets Manager | 5 secrets | ~$2.00 |
| CloudWatch Logs | ~1GB/mes ingesta | ~$0.50 |
| S3 | 1GB PDFs + requests | ~$0.03 |
| Data Transfer | ~50GB/mes | ~$4.50 |
| **Total estimado** | | **~$30.50/mes** |

> 💡 **Ahorro**: Reserved Instances 1 año → ~40% descuento. Spot instances para staging.

---

## 13. Checklist de entrega a cliente (On-Prem)

Si el cliente hostea en su servidor (licencia perpetua):

- [ ] Docker + Docker Compose instalados
- [ ] PostgreSQL 16 local o Docker
- [ ] `docker-compose.yml` + `.env` configurado
- [ ] Caddy como reverse proxy + TLS (Let's Encrypt o cert propio)
- [ ] Backup cron: `pg_dump` diario + retención 30 días
- [ ] Documentar restore procedure
- [ ] Firewall: solo 80/443 expuestos, 5432 solo localhost
- [ ] Log rotation configurado (logrotate)
- [ ] Monitoring básico: `watch -n 60 docker stats` o Prometheus/Grafana local

---

## Referencias

- [AWS Free Tier](https://aws.amazon.com/free/)
- [RDS PostgreSQL Best Practices](https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/CHAP_PostgreSQL.html)
- [Caddy Documentation](https://caddyserver.com/docs/)
- [GitHub Actions Deployment](https://docs.github.com/en/actions/deployment)